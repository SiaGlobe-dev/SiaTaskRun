/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Controls;
using SiaGlobe.UI.Kit.Windows;
using SiaTaskRun.ViewModels;

namespace SiaTaskRun.Views;

/// <summary>Журнал программы на канонической рамке SiaFrameWindow: очистка и прокручиваемый текст.</summary>
public sealed class JournalWindow : SiaFrameWindow
{
    private static JournalWindow? _open;
    private readonly MainViewModel _vm;
    private readonly TextBox _journal;
    private Button? _clear;

    public JournalWindow(SiaUiRuntime runtime, MainViewModel vm) : base(runtime, false)
    {
        _vm = vm;
        Width = 1060;
        Height = 720;
        MinWidth = 820;
        MinHeight = 560;
        WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.CenterOwner;
        SetHeaderKeys("journal.title", null);

        _journal = new TextBox
        {
            Text = vm.FilteredJournal,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
            FontSize = 14,
        };
        _journal.Themed(TextBox.FontFamilyProperty, "FlMonoFont");
        ScrollViewer.SetVerticalScrollBarVisibility(_journal, ScrollBarVisibility.Auto);

        _clear = new Button { Content = runtime.Host.GetText("journal.clear"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 10) };
        _clear.Classes.Add("ghost");
        _clear.Click += (_, _) => _vm.ClearJournal();

        var grid = new Grid { Margin = new Thickness(18, 14, 18, 12), RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(_clear, 0);
        Grid.SetRow(_journal, 1);
        grid.Children.Add(_clear);
        grid.Children.Add(_journal);
        Body = grid;

        vm.PropertyChanged += OnVmPropertyChanged;
        Closed += (_, _) =>
        {
            vm.PropertyChanged -= OnVmPropertyChanged;
            if (ReferenceEquals(_open, this)) _open = null;
        };
        Opened += (_, _) => Dispatcher.UIThread.Post(() => _journal.CaretIndex = _journal.Text?.Length ?? 0);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.FilteredJournal) or nameof(MainViewModel.JournalText))
            Dispatcher.UIThread.Post(() => _journal.Text = _vm.FilteredJournal);
    }

    protected override void OnRuntimeChanged()
    {
        if (_clear is not null) _clear.Content = Runtime.Host.GetText("journal.clear");
        base.OnRuntimeChanged();
    }

    public static void ShowFor(Window owner, MainViewModel vm, SiaUiRuntime runtime)
    {
        if (_open is { IsVisible: true }) { _open.Activate(); return; }
        var window = new JournalWindow(runtime, vm);
        _open = window;
        window.Show(owner);
    }
}
