/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SiaTaskRun.Services;
using SiaTaskRun.ViewModels;

namespace SiaTaskRun.Views;

public partial class JournalWindow : Window
{
    private static JournalWindow? _open;
    public Localizer Loc => Localizer.Instance;

    public JournalWindow()
    {
        InitializeComponent();
        SiaTaskRun.Controls.WindowChrome.AttachDrag(this, JournalHeader);
        Closed += (_, _) => { if (ReferenceEquals(_open, this)) _open = null; };
    }

    public static void ShowFor(Window owner, MainViewModel vm)
    {
        if (_open is { IsVisible: true }) { _open.Activate(); return; }
        var window = new JournalWindow { DataContext = vm };
        _open = window;
        window.Show(owner);
        Dispatcher.UIThread.Post(() =>
        {
            window.JournalBox.CaretIndex = window.JournalBox.Text?.Length ?? 0;
        });
    }

    private void OnClear(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.ClearJournal();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
