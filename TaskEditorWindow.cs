/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Windows;
using SiaTaskRun.ViewModels;
using SiaTaskRun.Views;

namespace SiaTaskRun;

/// <summary>Редактор дела на канонической рамке SiaFrameWindow; содержимое — только прикладное тело.</summary>
public sealed class TaskEditorWindow : SiaFrameWindow
{
    private readonly MainViewModel _vm;
    private readonly TaskEditorView _view;

    public TaskEditorWindow(SiaUiRuntime runtime, MainViewModel vm) : base(runtime, false)
    {
        _vm = vm;
        Width = 1120;
        Height = 900;
        MinWidth = 900;
        MinHeight = 640;
        WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.CenterOwner;

        _view = new TaskEditorView(runtime, vm);
        Body = _view;
        SetHeaderLiteral(vm.EditorTitle, "");
        // Канон редактирования: сохранение — главное действие в шапке SiaFrameWindow.
        // Отмена — системный × / закрытие; нижних дублирующих кнопок в форме нет.
        SetHeaderPrimaryAction("ICON-042", "editor.save", SaveFromHeader);
        vm.PropertyChanged += OnVmPropertyChanged;
        Closed += (_, _) =>
        {
            vm.PropertyChanged -= OnVmPropertyChanged;
            _view.Detach();
        };
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.EditorTitle))
            SetHeaderLiteral(_vm.EditorTitle, "");
    }

    /// <summary>Тот же обработчик, что на кнопке «Сохранить» в шапке; доступен каналу приёмки.</summary>
    public void SaveFromHeader()
    {
        _vm.SaveDraft();
        if (!_vm.IsEditorOpen) Close();
    }

    public void ScrollEditor(double y) => _view.ScrollEditor(y);
    public void ScrollEditorToBottom() => _view.ScrollEditorToBottom();
    public double ScrollY => _view.ScrollY;
    public double ScrollExtent => _view.ScrollExtent;
    public double ScrollViewport => _view.ScrollViewport;
}
