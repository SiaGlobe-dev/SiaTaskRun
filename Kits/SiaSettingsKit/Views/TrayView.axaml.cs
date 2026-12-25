/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;

namespace SiaSettingsKit.Views;

public partial class TrayView : UserControl
{
    public TrayView() => AvaloniaXamlLoader.Load(this);

    private SettingsViewModel? Vm => DataContext as SettingsViewModel;

    /// Выбор плитки в галерее значков.
    private void OnTileClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        if (sender is Button { DataContext: GalleryTile tile }) Vm.SelectedVariant = tile.Id;
    }

    /// Загрузить ZIP-набор от SiaIcons: распаковываем в папку программы (icons\) и обновляем галерею.
    private async void OnLoadIconSet(object? sender, RoutedEventArgs e)
    {
        try
        {
            var vm = Vm;
            if (vm is null) return;

            var top = TopLevel.GetTopLevel(this);
            if (top?.StorageProvider is null)
            {
                vm.Note = "Выбор файла недоступен в этом окне.";
                return;
            }

            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Набор иконок SiaIcons (ZIP)",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Набор иконок (ZIP)") { Patterns = new[] { "*.zip" } }
                }
            });

            if (files.Count == 0) return;

            var path = files[0].TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                vm.Note = "Не удалось прочитать выбранный файл.";
                return;
            }

            await Task.Run(() => IconSet.ImportZip(path!, vm.Context.ProgramDir));
            vm.ReloadGallery();
            vm.Note = "Набор иконок загружен. Выбери плитку и нажми кнопку действия.";
        }
        catch (Exception ex)
        {
            if (Vm is not null) Vm.Note = "Не удалось загрузить набор: " + ex.Message;
        }
    }

    /// Открыть SiaIcons в браузере — там создаются наборы.
    private void OnOpenSiaIcons(object? sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://siaplc.ru/icons/") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            if (Vm is not null) Vm.Note = "Не удалось открыть SiaIcons: " + ex.Message;
        }
    }
}
