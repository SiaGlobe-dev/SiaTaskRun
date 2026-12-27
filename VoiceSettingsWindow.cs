/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System.Text.Json.Nodes;
using Avalonia;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Windows;
using SiaTaskRun.ViewModels;
using SiaTaskRun.Views;

namespace SiaTaskRun;

/// <summary>Окно настройки голоса на канонической рамке SiaFrameWindow; содержимое — VoiceSettingsView.</summary>
public sealed class VoiceSettingsWindow : SiaFrameWindow
{
    private readonly VoiceSettingsView _view;

    public VoiceSettingsWindow(SiaUiRuntime runtime, MainViewModel vm) : base(runtime, false)
    {
        Width = 1080;
        Height = 900;
        MinWidth = 860;
        MinHeight = 640;
        WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.CenterOwner;
        SetHeaderKeys("voice.window_title", null);

        _view = new VoiceSettingsView(runtime, vm);
        Body = _view;
        Opened += (_, _) => _view.OnOpened();
        Closed += (_, _) => _view.Detach();
    }

    public JsonObject InspectState() => _view.InspectState();
    public void ScrollVoice(double y) => _view.ScrollVoice(y);
    public void ScrollVoiceToBottom() => _view.ScrollVoiceToBottom();
    public double VoiceScrollY => _view.VoiceScrollY;
    public double VoiceScrollExtent => _view.VoiceScrollExtent;
    public double VoiceScrollViewport => _view.VoiceScrollViewport;
}
