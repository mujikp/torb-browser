namespace TORB;

public sealed partial class BrowserForm
{
    private Button? backgroundImageToggle, backgroundVideoToggle, backgroundAudioToggle;
    private void AddBackgroundControls()
    {
        backgroundImageToggle = ChromeButton("", () => SetBackgroundPreference(0), 98);
        backgroundVideoToggle = ChromeButton("", () => SetBackgroundPreference(1), 98);
        backgroundAudioToggle = ChromeButton("", () => SetBackgroundPreference(2), 88);
        backgroundImageToggle.Name = "ToggleBackgroundImages";
        backgroundVideoToggle.Name = "ToggleBackgroundVideos";
        backgroundAudioToggle.Name = "ToggleBackgroundAudio";
        backgroundTools.Controls.Add(backgroundImageToggle); backgroundTools.Controls.Add(backgroundVideoToggle); backgroundTools.Controls.Add(backgroundAudioToggle);
        var settings = ChromeButton("背景を設定", () => { SetSettingsOpen(true); settingsPanel!.AutoScrollPosition = Point.Empty; }, 100);
        settings.Name = "OpenBackgroundSettings"; backgroundTools.Controls.Add(settings);
        RefreshBackgroundControls();
    }
    private void RefreshBackgroundControls()
    {
        bool video = appearance.Current.VideoFile != null || appearance.Current.VideoFolder != null;
        bool image = appearance.Current.BackgroundFile != null || appearance.Current.SlideshowFolder != null;
        if (backgroundImageToggle != null) backgroundImageToggle.Visible = image && !video;
        if (backgroundVideoToggle != null) backgroundVideoToggle.Visible = video;
        if (backgroundAudioToggle != null) backgroundAudioToggle.Visible = video;
        if (backgroundImageToggle != null) backgroundImageToggle.Text = "画像 " + (appearance.Current.ShowBackgroundImages ? "ON" : "OFF");
        if (backgroundVideoToggle != null) backgroundVideoToggle.Text = "動画 " + (appearance.Current.ShowBackgroundVideos ? "ON" : "OFF");
        if (backgroundAudioToggle != null) backgroundAudioToggle.Text = "音声 " + (appearance.Current.IsBackgroundMuted ? "OFF" : "ON");
    }
    private void SetBackgroundPreference(int kind)
    {
        var previous = appearance.Current;
        var changed = kind switch
        {
            0 => previous with { ShowBackgroundImages = !previous.ShowBackgroundImages },
            1 => previous with { ShowBackgroundVideos = !previous.ShowBackgroundVideos },
            _ => previous with { IsBackgroundMuted = !previous.IsBackgroundMuted }
        };
        try
        {
            bool wasVisible = HasBackdrop;
            appearance.Save(changed);
            videoPlayer.SetMuted(changed.IsBackgroundMuted);
            videoPlayer.SetVisualEnabled(changed.ShowBackgroundVideos);
            if (changed.ShowBackgroundImages) backgroundClock.Start(); else backgroundClock.Stop();
            if (wasVisible != HasBackdrop) { reader.TransparentBackdrop = HasBackdrop; Render(); }
            RefreshBackgroundControls();
            if (kind != 2) InvalidateBackdrop();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { status.Text = error.Message; }
    }
}
