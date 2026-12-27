/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SiaTaskRun.ViewModels;

namespace SiaTaskRun.Views;

/// <summary>Только прикладное тело главного окна: приветствие, список дел и диагностика IPC.</summary>
public partial class MainBody : UserControl
{
    private readonly MainWindow _window;
    private readonly MainViewModel _vm;

    public MainBody(MainWindow window, MainViewModel vm)
    {
        InitializeComponent();
        _window = window;
        _vm = vm;
        DataContext = vm;
    }

    public void SetPipeStatus(string text, bool active)
    {
        PipeStatusText.Text = text;
        PipeDot.Classes.Set("active", active);
    }

    private static TaskRow? RowOf(object? sender) => (sender as Control)?.DataContext as TaskRow;

    private void OnAddTask(object? sender, RoutedEventArgs e) => _vm.BeginAdd();

    private void OnJournalClick(object? sender, RoutedEventArgs e) => _window.ShowJournal();

    private void OnRunRow(object? sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _vm.RunNow(row);
    }

    private void OnEditRow(object? sender, RoutedEventArgs e)
    {
        // Подсказка «Изменить дело» остаётся поверх нового окна и обрезается его шапкой.
        // Гасим её до открытия редактора, чтобы не было артефакта.
        if (sender is Control source) ToolTip.SetIsOpen(source, false);
        if (RowOf(sender) is { } row) _vm.BeginEdit(row);
    }

    /// <summary>Двойной клик по телу карточки открывает то же окно, что и кнопка «Изменить».</summary>
    private void OnTaskCardDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Handled || sender is not Control card || RowOf(card) is not { } row) return;

        for (Visual? current = e.Source as Visual; current is not null && !ReferenceEquals(current, card); current = current.GetVisualParent())
        {
            if (current is Button or CheckBox or ToggleButton or RadioButton) return;
        }

        ToolTip.SetIsOpen(card, false);
        _vm.BeginEdit(row);
        e.Handled = true;
    }

    private void OnDeleteRow(object? sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _vm.Delete(row);
    }

    private void OnResetPlan(object? sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _vm.ResetToPlan(row);
    }
}
