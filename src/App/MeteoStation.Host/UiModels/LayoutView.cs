namespace MeteoStation.Host.UiModels;

public sealed record LayoutView(
    string Title,
    DateTimeOffset GeneratedAtUtc,
    int RefreshSeconds = 10,
    string CurrentPath = "/",
    bool TextGlowEnabled = true
);
