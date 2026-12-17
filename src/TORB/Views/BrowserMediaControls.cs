namespace TORB;

public sealed partial class BrowserForm
{
    private Button? backgroundImageToggle, backgroundVideoToggle, backgroundAudioToggle;
    private void AddBackgroundControls()
    {
        backgroundImageToggle = ChromeButton("", () => SetBackgroundPreference(0), 122);
        backgroundVideoToggle = ChromeButton("", () => SetBackgroundPreference(1), 122);
        backgroundAudioToggle = ChromeButton("", () => SetBackgroundPreference(2), 112);
        backgroundImageToggle.Name = "ToggleBackgroundImages";
        backgroundVideoToggle.Name = "ToggleBackgroundVideos";
        backgroundAudioToggle.Name = "ToggleBackgroundAudio";
        tags.Controls.Add(backgroundImageToggle); tags.Controls.Add(backgroundVideoToggle); tags.Controls.Add(backgroundAudioToggle);
        RefreshBackgroundControls();
    }
    private void RefreshBackgroundControls()
    {
        if (backgroundImageToggle != null) backgroundImageToggle.Text = "背景画像 " + (appearance.Current.ShowBackgroundImages ? "ON" : "OFF");
        if (backgroundVideoToggle != null) backgroundVideoToggle.Text = "背景動画 " + (appearance.Current.ShowBackgroundVideos ? "ON" : "OFF");
        if (backgroundAudioToggle != null) backgroundAudioToggle.Text = "背景音 " + (appearance.Current.IsBackgroundMuted ? "OFF" : "ON");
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
