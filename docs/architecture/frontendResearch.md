# Frontend and No-JavaScript Live UI

This document describes the current frontend architecture in the MeteoStation host. It is intentionally implementation-focused; older external research notes have been replaced by the patterns the repository actually uses.

## Goals

- Keep the browser security policy at `script-src 'none'`.
- Render pages and fragments with RazorSlices.
- Keep the dashboard usable without client-side JavaScript, htmx, Blazor, Datastar, or SSE browser code.
- Preserve Native AOT compatibility by using Minimal APIs and compiled RazorSlice proxies.
- Make live data feel current while bounding DOM growth and server resource use.

## Page Model

The app serves complete HTML pages from Minimal API endpoints:

- `/` dashboard
- `/stations`
- `/stations/{stationId}`
- `/history`
- `/alerts`
- `/failures`
- `/status`
- `/settings`

Shared chrome is rendered by `Slices/Layout.cshtml`. Repeated tables/cards live under `Slices/Partials/`. Static files are served from `wwwroot`.

The layout includes same-origin navigation only. Management forms post to same-origin endpoints and are additionally protected by the management access middleware.

## Live Model

Live areas are not DOM-patched by JavaScript. They are isolated iframe documents served by `/live/...` endpoints:

- `/live/dashboard/frame`
- `/live/stations/frame`
- `/live/stations/{stationId}/detail`
- `/live/stations/{stationId}/summary`
- `/live/stations/{stationId}/charts`
- `/live/command-complete`

Each live endpoint delegates to `LiveFrameStreamRenderer`. The renderer:

1. Starts a `text/html` iframe response.
2. Writes frame-level markup and CSS.
3. Renders an initial RazorSlice snapshot.
4. Subscribes to the weather reading event bus when event-driven updates are needed.
5. Appends new snapshot markup on a timer or when a relevant reading arrives.
6. Flushes the response after snapshots so the browser can paint incrementally.
7. Ends the frame with a refresh instruction when the stream reaches its DOM byte, age, or snapshot budget.

This gives a native-browser update loop:

```text
server state changes
  -> weather reading event bus notifies live renderer
  -> RazorSlice renders another snapshot
  -> iframe receives appended HTML
  -> CSS displays the newest snapshot
  -> iframe reconnects when the stream budget is exhausted
```

The parent page does not reload for ordinary live updates.

## Security Policy

`MeteoStationSecurityHeaders` applies:

- `script-src 'none'`
- `default-src 'self'`
- `frame-src 'self' about:`
- `frame-ancestors 'self'`
- `object-src 'none'`
- `form-action 'self'`
- `img-src 'self' data:`
- `style-src 'self' 'unsafe-inline'`

Inline styles are currently allowed because RazorSlice documents and SVG/chart output use server-generated styling. Browser JavaScript remains disabled by policy.

## Settings and Commands

The settings page is a normal HTML form backed by:

- `GET /settings`
- `POST /settings`

Adapter reconnects use:

- `POST /adapters/{serial}/reconnect`

Management access is restricted to loopback/private-network clients unless `MeteoStation:Security:AllowPublicManagement` is enabled. Same-origin POST checks protect browser-submitted mutations.

Command completion UI is served by `/live/command-complete`, keeping the no-JS model consistent with other iframe flows.

## Charts

Charts are server-rendered SVG:

- `/charts/{metric}.svg`

Station detail pages and live station chart frames request these SVGs as images/documents. The chart renderer normalizes metric names, ranges, warmup-sensitive values, axes, ticks, and point rendering on the server.

## Operational JSON

The UI is HTML-first, but diagnostics and exports are JSON:

- `/export`
- `/api/diagnostics/adapters`
- `/api/diagnostics/stations`
- `/api/diagnostics/alerts`

These responses use source-generated JSON metadata through `MeteoJsonContext`.

## Implementation Rules

- Use RazorSlices for page and snapshot markup.
- Keep live updates inside iframe documents unless the no-JS rule changes.
- Do not introduce browser-side JavaScript libraries for polling, SSE, DOM morphing, or commands.
- When adding a live region, expose a dedicated `/live/...` endpoint and route it through `LiveFrameStreamRenderer`.
- Keep forms same-origin and let the existing management access middleware guard mutations.
- If a new JSON response type is exposed, add it to the source-generated JSON context.
- If a live stream can grow indefinitely, give it a clear reconnect budget.

## Known Tradeoffs

- No JavaScript means no parent-page DOM patching or morphing.
- Iframes have independent document lifecycles and carry more browser overhead than simple DOM nodes.
- Focus preservation inside a live region is limited because snapshots are newly appended markup.
- Live iframe height must be handled with fixed/responsive layout constraints; there is no script-based auto-height negotiation.
- This model favors dashboards, status panels, charts, and command completion. Avoid using live snapshot replacement around actively edited form fields.
