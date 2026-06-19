Yes — **RazorSlices can be the renderer for reactive-style DOM refreshes**, but **RazorSlices itself is not the reactive layer**.

Think of it this way:

```text
state changes
   ↓
server decides which UI region is stale
   ↓
RazorSlice renders fresh HTML for that region
   ↓
htmx / Datastar / Turbo / tiny JS / iframe swaps or reloads it
```

RazorSlices gives you fast, AOT-friendly, server-side HTML templates for Minimal APIs. It does not maintain a render tree, track dependencies, diff the DOM, or push updates to the browser by itself. The repo describes it as lightweight Razor templates for ASP.NET Core without MVC, Razor Pages, or Blazor, optimized for unbuffered rendering and compatible with trimming/native AOT; it also generates strongly typed proxy `Create(...)` methods for `.cshtml` slices. ([GitHub][1]) ASP.NET Core’s Native AOT guidance still points you toward Minimal APIs rather than MVC, so RazorSlices is a good fit for this architecture. ([Microsoft Learn][2])

The clean pattern is: **make each reactive island a slice-backed fragment endpoint**.

## The pattern I’d use

Use RazorSlices for the fragment:

```razor
@* Slices/CartPanel.cshtml *@
@inherits RazorSlice<CartVm>

<section id="cart-panel"
         hx-get="/ui/cart"
         hx-trigger="cartChanged from:body"
         hx-swap="morph:outerHTML"
         data-version="@Model.Version">
    <a href="/cart">Cart (@Model.Count)</a>
    <strong>@Model.Total.ToString("C")</strong>
</section>
```

Then expose that slice through a Minimal API endpoint:

```csharp
app.MapGet("/ui/cart", (CartStore carts) =>
{
    var vm = carts.GetCurrentCart();

    // .NET 8/9 style. In .NET 10+, the README also documents Results.RazorSlice<...>().
    return Results.Extensions.RazorSlice<App.Slices.CartPanel, CartVm>(vm);
});
```

After a mutation, tell the browser that the cart is stale:

```csharp
app.MapPost("/cart/items/{id:int}", async Task<IResult> (
    int id,
    CartStore carts,
    HttpContext http) =>
{
    await carts.AddAsync(id, http.RequestAborted);

    // htmx will dispatch this event; the slice root listens with "from:body".
    http.Response.Headers.Append("HX-Trigger", "cartChanged");

    return TypedResults.NoContent();
});
```

That is “reactive enough” for a hypermedia app: the server owns state, the browser receives an invalidation signal, and the DOM region refreshes itself. htmx explicitly supports server-triggered client events with `HX-Trigger`, and the `from:body` modifier is the usual way to listen for those response-header events from another element. ([htmx.org][3])

For `hx-swap="morph:outerHTML"`, load htmx plus the Idiomorph extension. Morphing is useful because it mutates existing DOM nodes instead of bluntly replacing everything, which helps preserve focus and other client-side state. ([htmx.org][4]) Without morphing, use plain `hx-swap="outerHTML"`.

## For real server push

For push updates, I would usually send **invalidation events**, not full HTML, over SSE:

```html
<div hx-ext="sse" sse-connect="/events">
    <section id="cart-panel"
             hx-get="/ui/cart"
             hx-trigger="cartChanged from:body, sse:cart"
             hx-swap="morph:outerHTML">
        ...
    </section>
</div>
```

Server:

```csharp
app.MapGet("/events", async Task (
    HttpContext http,
    CartEventBus events) =>
{
    http.Response.ContentType = "text/event-stream";

    await foreach (var _ in events.CartChanged(http.RequestAborted))
    {
        await http.Response.WriteAsync("event: cart\n", http.RequestAborted);
        await http.Response.WriteAsync("data: changed\n\n", http.RequestAborted);
        await http.Response.Body.FlushAsync(http.RequestAborted);
    }
});
```

The htmx SSE extension can connect to an EventSource from HTML, listen for named server events, and either swap event data directly or trigger HTTP callbacks with `hx-trigger="sse:<event_name>"`. ([htmx.org][5]) The callback version above keeps RazorSlices on normal HTTP fragment endpoints, avoids SSE HTML escaping headaches, and makes caching/versioning easier.

## Where RazorSlices fits exactly

RazorSlices is your:

```text
ViewModel -> HTML fragment
```

It is not your:

```text
observable state -> automatic browser DOM mutation
```

But this is fine. In a hypermedia app, “reactivity” is usually just **invalidation plus re-render plus swap**.

RazorSlices also supports rendering slices from slices, layouts, and direct rendering to response/body writers and text outputs, so you can reuse the same slice for the initial page and for later fragment refreshes. ([GitHub][1]) That is the important part: don’t create separate “full page markup” and “AJAX markup.” Create one slice per stable UI region.

## Native AOT gotcha

For AOT route handlers, I would be careful about returning `Slices.SomeSlice.Create(model)` directly. The README documents direct `Create(...)` usage, but there is currently an open RazorSlices issue about the ASP.NET Core Request Delegate Generator/native AOT path when returning the result of a slice proxy `Create()` directly from route handlers. The issue says the safer path was returning the result of `Results.RazorSlice<TSliceProxy>()`/extension-style APIs instead. ([GitHub][6])

So for now, in Native AOT code, I’d prefer:

```csharp
Results.Extensions.RazorSlice<App.Slices.CartPanel, CartVm>(vm)
```

or, on .NET 10+:

```csharp
Results.RazorSlice<App.Slices.CartPanel, CartVm>(vm)
```

Then publish AOT frequently and treat warnings seriously; ASP.NET Core’s Native AOT docs explicitly recommend reviewing and fixing AOT warnings during publish. ([Microsoft Learn][2])

## What about your iframe approach?

An iframe can simulate “reactive islands” by reloading a child document, but it is a separate nested browsing context. That means you are refreshing an embedded page, not patching the parent DOM. ([MDN Web Docs][7])

I’d keep iframes only when you need isolation: untrusted UI, cross-origin embedding, sandboxing, or a truly independent mini-app. For normal same-origin UI regions, htmx/Datastar/Turbo-style fragment replacement is cleaner: shared CSS, shared accessibility tree, no nested history weirdness, no `postMessage` bridge, and no layout fights.

## If you want “real reactive hypermedia”

Look at Datastar if you want something closer to reactive signals plus server-driven DOM morphing. Its docs describe backend-driven element patching, default DOM morphing, and SSE `datastar-patch-elements` events; the guide even shows a .NET service example. ([Datastar][8]) There is an official Datastar .NET repo/package targeting .NET 8+, though for Native AOT you should still test the publish output and warnings yourself. ([GitHub][9])

With Datastar, RazorSlices can still be the template layer:

```text
RazorSlice renders <div id="cart-panel">...</div>
Datastar patches/morphs it into the DOM
```

That is probably the closest thing to “RazorSlices simulating reactive DOM updates” without turning the app into Blazor/React.

## My recommendation

For a Native AOT hypermedia app, use this stack:

```text
Minimal APIs
+ RazorSlices
+ stable fragment endpoints
+ htmx for event/poll/form refresh
+ SSE only for invalidation/push
+ Idiomorph if you care about preserving DOM state
```

Avoid iframes unless you specifically need document isolation. RazorSlices can absolutely power reactive-style refreshes, but the reactivity should be modeled explicitly as **slice invalidation**, not as Razor magically owning the DOM.

[1]: https://github.com/DamianEdwards/RazorSlices "GitHub - DamianEdwards/RazorSlices: Lightweight Razor-based templates for ASP.NET Core without MVC, Razor Pages, or Blazor. · GitHub"
[2]: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/native-aot?view=aspnetcore-10.0&utm_source=chatgpt.com "ASP.NET Core support for Native AOT"
[3]: https://htmx.org/headers/hx-trigger/?utm_source=chatgpt.com "HX-Trigger Response Headers"
[4]: https://htmx.org/extensions/idiomorph/?utm_source=chatgpt.com "htmx Idiomorph Extension"
[5]: https://htmx.org/extensions/sse/ "</> htmx ~ The htmx Server Sent Event (SSE) Extension Extension"
[6]: https://github.com/DamianEdwards/RazorSlices/issues/105 "Issue with request delegate generator (native AOT) & returning result of calling slice proxy `Create()` method directly from route handler · Issue #105 · DamianEdwards/RazorSlices · GitHub"
[7]: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe?utm_source=chatgpt.com "<iframe> HTML inline frame element - MDN Web Docs"
[8]: https://data-star.dev/guide/getting_started?utm_source=chatgpt.com "Getting Started Guide"
[9]: https://github.com/starfederation/datastar-dotnet?utm_source=chatgpt.com "starfederation/datastar-dotnet"


Given **hard no-JS**, I would **not** use SSE as the browser-side DOM refresh mechanism. I would use SSE only for **C#↔C# event transport**, and use RazorSlices with **iframe document replacement** or **chunked HTML streaming** for the actual no-JS browser UI.

The boundary is important:

```text
Good fit:
SSE → C# server/client event bus → RazorSlice renders HTML → iframe/full document refresh

Bad fit under no-JS:
SSE → browser DOM patch
```

## Why SSE does not solve no-JS DOM updates

ASP.NET Core 10’s `TypedResults.ServerSentEvents` / `Results.ServerSentEvents` is real and useful: it can return a stream of values or `SseItem<T>` objects over one HTTP response, with event type, ID, and data payload support. ([Microsoft Learn][1])

But in the browser, SSE is exposed through the **`EventSource` Web API**. The HTML standard describes usage as creating an `EventSource` object and registering event listeners; MDN likewise says incoming messages are delivered “to your code” as events. ([html.spec.whatwg.org][2]) Milan’s article also eventually consumes the stream with JavaScript:

```js
const eventSource = new EventSource('/orders/realtime/with-replays');
eventSource.addEventListener('orders', ...)
```

([milanjovanovic.tech][3])

So under a strict no-JS rule, SSE can deliver bytes, but it cannot instruct the browser to replace `<div id="cart">...</div>`. There is no native HTML element equivalent to:

```html
<div sse-source="/events" sse-swap="#cart"></div>
```

That behavior only exists when a JS library or your own JS listens to `EventSource` and mutates the DOM.

## Where LaunchDarkly.EventSource fits

`launchdarkly/dotnet-eventsource` is a **.NET SSE client**, not a browser DOM updater. Its own docs describe it as allowing .NET developers to consume SSE from a remote API; its API exposes `MessageReceived`, `Opened`, `Closed`, `Error`, and `StartAsync()` for a C# process. ([GitHub][4]) The NuGet package is currently `LaunchDarkly.EventSource` 5.3.0 and targets .NET Standard 2.0 / .NET Framework 4.6.2. ([NuGet][5])

So it is useful for this:

```text
external SSE source
   ↓
LaunchDarkly.EventSource in your ASP.NET Core server
   ↓
C# event bus / channel / state cache
   ↓
RazorSlices render new HTML
   ↓
iframe or full-document refresh shows new state
```

It is not useful for this:

```text
external SSE source
   ↓
browser updates DOM with no JS
```

That second path has no native browser mechanism.

## The no-JS pattern I would actually use

Keep the iframe, but make it more disciplined: treat each iframe as a **reactive document island**. The island refreshes itself using native browser navigation, not JS.

Outer page:

```html
<iframe
    title="Cart"
    src="/frames/cart?after=-1"
    loading="eager">
</iframe>
```

`iframe` is the correct primitive here because it embeds a separate nested browsing context with its own document and navigation lifecycle. ([MDN Web Docs][6])

Then the frame document is a RazorSlice:

```razor
@* Slices/CartFrame.cshtml *@
@inherits RazorSlice<CartFrameVm>

<!doctype html>
<html lang="en">
<head>
    <meta charset="utf-8">

    <!-- No JS: this navigates the iframe to the next long-poll request. -->
    <meta http-equiv="refresh"
          content="0;url=/frames/cart?after=@Model.Version">

    <link rel="stylesheet" href="/css/frame.css">
</head>
<body>
    <main>
        @(await RenderPartialAsync<CartPanel, CartVm>(Model.Cart))
    </main>
</body>
</html>
```

RazorSlices supports strongly typed models, partial slice rendering, direct rendering to response/stream abstractions, Minimal API results, trimming, and Native AOT with Minimal APIs. ([GitHub][7])

The endpoint should **long-poll**, not busy refresh:

```csharp
app.MapGet("/frames/cart", async (
    long after,
    CartFrameStore cartFrames,
    CancellationToken ct) =>
{
    var vm = await cartFrames.WaitForChangeAfterAsync(
        after,
        maxWait: TimeSpan.FromSeconds(25),
        ct);

    return Results.RazorSlice<App.Slices.CartFrame, CartFrameVm>(vm);
});
```

The important behavior is inside `WaitForChangeAfterAsync`:

```text
if currentVersion > after:
    return immediately
else:
    wait until cart changes or timeout
```

When the response finally arrives, the iframe displays the updated RazorSlice document, then the `<meta http-equiv="refresh">` starts the next long-poll navigation. MDN documents `http-equiv="refresh"` as a browser processing instruction that refreshes or redirects a document after a specified interval. ([MDN Web Docs][8])

That gives you this loop:

```text
iframe GET /frames/cart?after=12
   server holds request
   cart changes to version 13
   RazorSlice renders complete iframe document
browser displays new iframe document
meta refresh navigates iframe to /frames/cart?after=13
   server holds again
```

This is **not SSE**, but it is the closest faithful no-JS equivalent to reactive islands.

## Where .NET 10 SSE can still be combined with slices

Use SSE as the **internal event pipe**, not as the browser rendering pipe.

Example C# SSE endpoint:

```csharp
app.MapGet("/events/cart", (
    CartEventStream stream,
    CancellationToken ct) =>
{
    return TypedResults.ServerSentEvents(
        stream.ReadAllAsync(ct),
        eventType: "cart");
});
```

A C# consumer can subscribe:

```csharp
using LdEventSource = LaunchDarkly.EventSource.EventSource;

public sealed class UpstreamCartListener : BackgroundService
{
    private readonly CartFrameStore _cartFrames;

    public UpstreamCartListener(CartFrameStore cartFrames)
    {
        _cartFrames = cartFrames;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var source = new LdEventSource(
            new Uri("https://upstream.example.com/events/cart"));

        source.MessageReceived += (_, args) =>
        {
            var eventName = args.EventName;
            var data = args.Message.Data;

            // Parse data, update state, increment version,
            // release any pending iframe long-poll waiters.
            _cartFrames.ApplyUpstreamEvent(eventName, data);
        };

        await source.StartAsync();
    }
}
```

LaunchDarkly’s `MessageReceivedEventArgs` exposes the received `MessageEvent`, including event name and data; `MessageEvent` stores the SSE event name, data, last event ID, and origin. ([launchdarkly.github.io][9])

Then your browser still sees only this:

```text
RazorSlice-rendered iframe documents
```

No browser JS required.

## Alternative: chunked HTML streaming, not SSE

For append-only UI — logs, progress, notification feed, build output — you can skip SSE and stream plain HTML into an iframe:

```csharp
app.MapGet("/frames/activity", async (
    HttpContext http,
    ActivityFeed feed,
    CancellationToken ct) =>
{
    http.Response.ContentType = "text/html; charset=utf-8";
    http.Response.Headers.CacheControl = "no-cache";

    await http.Response.WriteAsync("""
        <!doctype html>
        <html lang="en">
        <head>
            <meta charset="utf-8">
            <link rel="stylesheet" href="/css/frame.css">
        </head>
        <body>
        <ol>
        """, ct);

    await http.Response.Body.FlushAsync(ct);

    await foreach (var item in feed.ReadAllAsync(ct))
    {
        var slice = App.Slices.ActivityItem.Create(item);
        slice.HttpContext = http;

        await slice.RenderAsync(
            http.Response.BodyWriter,
            cancellationToken: ct);

        await http.Response.BodyWriter.FlushAsync(ct);
    }
});
```

RazorSlice exposes `RenderAsync(PipeWriter, ...)` and `RenderAsync(TextWriter, ...)`, so this style fits its rendering model directly. ([GitHub][10])

But this is only good for **append-only** UI. HTML streaming can append new nodes as the parser receives more markup; it cannot delete or replace earlier DOM nodes without script. For replacement semantics, use the iframe long-poll document replacement pattern.

## Native AOT note

For a Native AOT Minimal API app, keep the browser-facing endpoints HTML-first. RazorSlices explicitly targets trimming/native AOT with Minimal APIs. ([GitHub][7])

For JSON SSE payloads, remember that Native AOT Minimal APIs require `System.Text.Json` source-generation metadata for HTTP body types. Microsoft’s Native AOT guidance says Minimal API JSON payload types must be configured on a registered `JsonSerializerContext`. ([Microsoft Learn][11]) If your SSE events are just strings, this concern is smaller. If your SSE events are DTOs, source-generate the DTO metadata.

## Verdict

Use this architecture:

```text
C# domain event
   ↓
versioned server state / Channel / event bus
   ↓
RazorSlice renders a complete island document
   ↓
iframe long-poll + meta refresh replaces the island
```

Use .NET 10 SSE and `LaunchDarkly.EventSource` only when another **C# process** needs to subscribe to events:

```text
C# server → SSE → C# client
```

Do **not** expect this to work under no-JS:

```text
SSE → browser → DOM patch
```

For strict no-JS hypermedia, the iframe is not a hack; it is the update boundary. RazorSlices can make the iframe documents fast, strongly typed, AOT-friendly, and composable, but the browser can only refresh/navigate documents, not surgically patch the parent DOM, unless you allow JavaScript.

[1]: https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-10.0?view=aspnetcore-10.0 "What's new in ASP.NET Core in .NET 10 | Microsoft Learn"
[2]: https://html.spec.whatwg.org/multipage/server-sent-events.html "HTML Standard"
[3]: https://www.milanjovanovic.tech/blog/server-sent-events-in-aspnetcore-and-dotnet-10 "Server-Sent Events in ASP.NET Core and .NET 10"
[4]: https://github.com/launchdarkly/dotnet-eventsource "GitHub - launchdarkly/dotnet-eventsource: Server-sent events (SSE) client implementation for .NET · GitHub"
[5]: https://www.nuget.org/packages/LaunchDarkly.EventSource/ "
        NuGet Gallery
        \| LaunchDarkly.EventSource 5.3.0
    "
[6]: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe?utm_source=chatgpt.com "<iframe> HTML inline frame element - MDN Web Docs"
[7]: https://github.com/DamianEdwards/RazorSlices "GitHub - DamianEdwards/RazorSlices: Lightweight Razor-based templates for ASP.NET Core without MVC, Razor Pages, or Blazor. · GitHub"
[8]: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/meta/http-equiv?utm_source=chatgpt.com "<meta http-equiv> HTML attribute - MDN Web Docs"
[9]: https://launchdarkly.github.io/dotnet-eventsource/api/LaunchDarkly.EventSource.MessageReceivedEventArgs.html "Class MessageReceivedEventArgs | LaunchDarkly EventSource for .NET "
[10]: https://raw.githubusercontent.com/DamianEdwards/RazorSlices/main/src/RazorSlices/RazorSlice.cs "raw.githubusercontent.com"
[11]: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/native-aot?view=aspnetcore-10.0&utm_source=chatgpt.com "ASP.NET Core support for Native AOT"

Yes. The annoying refresh comes from using **navigation** as the update primitive. With no browser JS, navigation can only refresh a **document**: the top page, or an iframe document. It cannot natively replace a random `<div>` inside the parent page. An iframe is a nested browsing context with its own document and navigation lifecycle, and `<meta http-equiv="refresh">` is document-level metadata that reloads or redirects the whole document it is inside. ([MDN Web Docs][1])

The better no-JS pattern is:

```text
parent page stays static
   ↓
commands POST into a hidden iframe
   ↓
server mutates C# state and publishes to Channel
   ↓
visible iframe keeps one HTTP response open
   ↓
server streams RazorSlice snapshots
   ↓
CSS shows only the latest snapshot
```

This removes the constant visible “whole page refresh” feeling.

## Use a hidden command iframe + visible streaming islands

Parent page:

```html
<!-- Absorbs form POST navigations so the top page never reloads. -->
<iframe
    name="commands"
    title="Command sink"
    width="0"
    height="0"
    style="position:absolute; inline-size:0; block-size:0; border:0">
</iframe>

<form method="post" action="/cart/items/42" target="commands">
    <button type="submit">Add to cart</button>
</form>

<iframe
    name="cart-frame"
    title="Cart"
    src="/frames/cart/live"
    class="island island-cart">
</iframe>
```

This is fully native HTML. The key is the iframe `name`: MDN documents that an iframe name is a targetable browsing-context name usable by `<form target="...">`, `<a target="...">`, and button/input `formtarget`. ([MDN Web Docs][1])

So the form does **not** navigate the top page. It navigates the invisible `commands` frame. The server action changes state and publishes to your C# channel. The visible cart frame receives the update through its already-open stream.

## Stream snapshots, do not reload the frame per update

Instead of this:

```text
cartChanged → iframe reloads /frames/cart
cartChanged → iframe reloads /frames/cart
cartChanged → iframe reloads /frames/cart
```

Do this:

```text
GET /frames/cart/live opens once
server writes initial snapshot
cartChanged → server writes another snapshot into same response
cartChanged → server writes another snapshot into same response
cartChanged → server writes another snapshot into same response
```

Inside the iframe document, use CSS to hide every snapshot except the last one:

```html
<style>
html, body {
    margin: 0;
}

#snapshots > .snapshot {
    display: none;
}

#snapshots > .snapshot:last-child {
    display: block;
}
</style>
```

The `:last-child` pseudo-class selects the last element among sibling elements, so as the server appends a new RazorSlice-rendered snapshot, CSS naturally reveals the newest one and hides the older ones. ([MDN Web Docs][2])

This is not a true DOM diff. It is **append-only HTML streaming plus CSS visibility**. But visually, it behaves much closer to “only this reactive part updated” than iframe reloads.

## RazorSlice snapshot

Create a slice that renders only the island state, not a full page.

```razor
@* Slices/CartSnapshot.cshtml *@
@inherits RazorSlice<CartSnapshotVm>

<article class="snapshot" data-version="@Model.Version">
    <strong>Cart</strong>

    <span>@Model.ItemCount item(s)</span>
    <span>@Model.Total.ToString("C")</span>

    @if (Model.ItemCount == 0)
    {
        <p>Your cart is empty.</p>
    }
    else
    {
        <ul>
            @foreach (var item in Model.Items)
            {
                <li>@item.Name × @item.Quantity</li>
            }
        </ul>
    }
</article>
```

RazorSlices is a good fit here because it supports strongly typed slice models, rendering directly to `TextWriter`, `Stream`, and `PipeWriter`, and Native AOT with ASP.NET Core Minimal APIs. ([GitHub][3])

## C# signal hub using Channels

Use the channel only as an invalidation signal. Do not try to send DOM instructions. The stream endpoint always re-renders current state.

```csharp
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

public sealed class IslandSignalHub
{
    private readonly object _gate = new();
    private readonly HashSet<Channel<long>> _subscribers = [];
    private long _version;

    public long Version => Volatile.Read(ref _version);

    public void Publish()
    {
        var version = Interlocked.Increment(ref _version);

        Channel<long>[] subscribers;
        lock (_gate)
        {
            subscribers = _subscribers.ToArray();
        }

        foreach (var subscriber in subscribers)
        {
            subscriber.Writer.TryWrite(version);
        }
    }

    public async IAsyncEnumerable<long> Listen(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var channel = Channel.CreateBounded<long>(
            new BoundedChannelOptions(capacity: 1)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest
            });

        lock (_gate)
        {
            _subscribers.Add(channel);
        }

        try
        {
            while (await channel.Reader.WaitToReadAsync(cancellationToken))
            {
                while (channel.Reader.TryRead(out var version))
                {
                    yield return version;
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _subscribers.Remove(channel);
            }

            channel.Writer.TryComplete();
        }
    }
}
```

Register one hub per island type, or a keyed hub if you have many resource-specific islands:

```csharp
builder.Services.AddSingleton<IslandSignalHub>();
```

## Streaming frame endpoint

This endpoint returns a normal `text/html` document, but keeps the response open and appends new RazorSlice snapshots.

```csharp
using System.Text;

app.MapGet("/frames/cart/live", async (
    HttpContext http,
    CartStore cartStore,
    IslandSignalHub cartSignals,
    CancellationToken ct) =>
{
    var response = http.Response;

    response.ContentType = "text/html; charset=utf-8";
    response.Headers.CacheControl = "no-store, no-cache, no-transform";

    // Useful when behind nginx; harmless elsewhere.
    response.Headers.Append("X-Accel-Buffering", "no");

    await response.StartAsync(ct);

    await using var writer = new StreamWriter(
        response.Body,
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        bufferSize: 16 * 1024,
        leaveOpen: true);

    await writer.WriteAsync("""
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">

<!-- Used only when this stream intentionally ends and reconnects. -->
<meta http-equiv="refresh" content="0;url=/frames/cart/live">

<style>
html, body {
    margin: 0;
}

#snapshots > .snapshot {
    display: none;
}

#snapshots > .snapshot:last-child {
    display: block;
}
</style>
</head>
<body>
<div id="snapshots">
""");

    await writer.FlushAsync();

    await RenderCartSnapshotAsync(http, writer, cartStore.GetSnapshot(), ct);

    var snapshotsWritten = 1;
    const int maxSnapshotsBeforeReconnect = 100;

    await foreach (var _ in cartSignals.Listen(ct))
    {
        var snapshot = cartStore.GetSnapshot();

        await RenderCartSnapshotAsync(http, writer, snapshot, ct);

        snapshotsWritten++;

        if (snapshotsWritten >= maxSnapshotsBeforeReconnect)
        {
            break;
        }
    }

    await writer.WriteAsync("""
</div>
</body>
</html>
""");

    await writer.FlushAsync();
});
```

The helper:

```csharp
static async ValueTask RenderCartSnapshotAsync(
    HttpContext http,
    TextWriter writer,
    CartSnapshotVm model,
    CancellationToken ct)
{
    var slice = MyApp.Slices.CartSnapshot.Create(model);

    slice.HttpContext = http;

    await slice.RenderAsync(
        writer,
        cancellationToken: ct);

    await writer.WriteLineAsync();
    await writer.FlushAsync();
}
```

The explicit flush matters. ASP.NET Core’s docs state that when writing via the response body writer, buffered data is not sent to the underlying response until flushed; the same practical rule applies here with the `TextWriter` sitting over the response stream. ([Microsoft Learn][4])

If you are behind nginx, buffering can defeat this pattern by batching the response until later. nginx documents that buffering can be controlled with `X-Accel-Buffering: no`, unless the proxy configuration ignores that header. ([Nginx][5])

## Mutation endpoint

Your form posts into the hidden `commands` iframe. The mutation endpoint changes state, publishes, and returns a tiny response.

```csharp
app.MapPost("/cart/items/{productId:int}", async (
    int productId,
    CartStore cartStore,
    IslandSignalHub cartSignals,
    CancellationToken ct) =>
{
    await cartStore.AddAsync(productId, ct);

    cartSignals.Publish();

    return TypedResults.NoContent();
});
```

Now the flow is:

```text
user clicks Add
   ↓
form POST goes to hidden iframe named "commands"
   ↓
ASP.NET Core updates cart
   ↓
cartSignals.Publish()
   ↓
/frames/cart/live appends new CartSnapshot slice
   ↓
CSS hides old snapshot, shows latest snapshot
```

The parent page does not reload. The cart iframe does not navigate per update. Only the visible island content changes.

## Why the reconnect meta tag is still there

The streaming trick accumulates old snapshots in the iframe DOM. CSS hides them, but they still exist. So you should occasionally reset the stream.

That is why the frame document includes:

```html
<meta http-equiv="refresh" content="0;url=/frames/cart/live">
```

The important detail is that the refresh timer starts after the page has fully loaded, and the page does not fully load until your streaming endpoint closes the HTML document. ([MDN Web Docs][6])

So the frame does **not** refresh after every update. It refreshes only when the server intentionally ends the stream, for example after 100 snapshots, after several minutes, or after memory pressure. That gives you a controlled cleanup cycle.

## What this solves

This pattern gives you:

```text
no browser JS
no Datastar
no htmx
no Blazor
no parent-page refresh
no iframe navigation per update
RazorSlices for rendering
Channels for invalidation
C# as the whole application model
```

It also keeps your current mental model:

```text
C# state → Channel → RazorSlice → HTML
```

The main change is that the channel now feeds a **long-lived HTML stream**, not a repeated iframe reload.

## What it cannot solve

There are still hard browser limits:

```text
No JS means no surgical parent DOM patch.
No JS means no morphing/diffing.
No JS means no automatic iframe height measurement.
No JS means focus preservation is weak.
```

If an island contains active form fields, streamed snapshot replacement can be hostile to typing because the newly visible snapshot is a new DOM subtree. For those cases, put the form itself inside its own targeted iframe, or update only after submit.

Also, do not create hundreds of live iframes. MDN notes that each iframe is a complete document environment and carries extra memory and compute cost. ([MDN Web Docs][1]) Group islands by update cadence: cart, notification count, job progress, live log, etc.

## Final recommendation

Use this as your no-JS “reactive” primitive:

```text
visible read model:
    iframe /frames/{island}/live
    server streams RazorSlice snapshots
    CSS shows latest snapshot

write model:
    forms target hidden iframe "commands"
    server mutates C# state
    server publishes to Channel

cleanup:
    close stream after N snapshots
    meta refresh reconnects the iframe
```

That is the cleanest fully C# / RazorSlices / Native AOT-compatible way to stop the constant whole-page refresh while staying faithful to hypermedia and no-JS constraints.

[1]: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe "<iframe> HTML inline frame element - HTML | MDN"
[2]: https://developer.mozilla.org/en-US/docs/Web/CSS/Reference/Selectors/%3Alast-child ":last-child CSS pseudo-class - CSS | MDN"
[3]: https://github.com/DamianEdwards/RazorSlices "GitHub - DamianEdwards/RazorSlices: Lightweight Razor-based templates for ASP.NET Core without MVC, Razor Pages, or Blazor. · GitHub"
[4]: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/middleware/request-response?view=aspnetcore-10.0&utm_source=chatgpt.com "Request and Response operations in ASP.NET Core"
[5]: https://nginx.org/en/docs/http/ngx_http_proxy_module.html?utm_source=chatgpt.com "Module ngx_http_proxy_module"
[6]: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/meta/http-equiv "<meta http-equiv> HTML attribute - HTML | MDN"
