/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace SiaSileroKit;

/// Установка пакета голоса в тот Python, которым запускается движок.
/// Тянет torch (~500 МБ), поэтому делается по команде человека и с ходом в журнале.
internal static class SileroInstaller
{
    /// pythonw не умеет отдавать вывод в консоль — для pip нужен обычный python.exe.
    public static string ConsolePython(string? python)
    {
        if (string.IsNullOrWhiteSpace(python)) return "python";
        try
        {
            var name = Path.GetFileName(python);
            if (string.Equals(name, "pythonw.exe", StringComparison.OrdinalIgnoreCase))
            {
                var console = Path.Combine(Path.GetDirectoryName(python) ?? "", "python.exe");
                if (File.Exists(console)) return console;
            }
        }
        catch { }
        return python;
    }

    /// Поставить/обновить silero-tts и перезапустить движок. Ход установки — построчно в журнал.
    public static async Task<bool> InstallPackageAsync(SileroEngine engine, SileroOptions options, Action<string> log)
    {
        var python = PythonLocator.Resolve(options.Python);
        if (python is null)
        {
            log("Установка голоса: Python не найден. Сначала установите Python (кнопка «Скачать Python»).");
            return false;
        }

        var exe = ConsolePython(python);
        log($"Установка голоса: {exe} -m pip install --upgrade silero-tts — это надолго (torch ~500 МБ).");

        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("-m");
            psi.ArgumentList.Add("pip");
            psi.ArgumentList.Add("install");
            psi.ArgumentList.Add("--upgrade");
            psi.ArgumentList.Add("silero-tts");
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONUTF8"] = "1";

            using var p = Process.Start(psi);
            if (p is null)
            {
                log("Установка голоса: не удалось запустить Python.");
                return false;
            }

            // Ход установки — построчно в журнал, чтобы было видно, что не зависло.
            var reader = Task.Run(async () =>
            {
                try
                {
                    string? line;
                    while ((line = await p.StandardOutput.ReadLineAsync().ConfigureAwait(false)) is not null)
                    {
                        if (line.Trim().Length > 0) log("pip: " + line.Trim());
                    }
                }
                catch { }
            });

            var errors = Task.Run(async () =>
            {
                try
                {
                    var err = await p.StandardError.ReadToEndAsync().ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(err)) log("pip (ошибки): " + err.Trim());
                }
                catch { }
            });

            await p.WaitForExitAsync().ConfigureAwait(false);
            await Task.WhenAll(reader, errors).ConfigureAwait(false);

            if (p.ExitCode != 0)
            {
                log($"Установка голоса: pip завершился с кодом {p.ExitCode}. Скорее всего нет интернета или не подходит версия Python.");
                return false;
            }

            log("Установка голоса: пакет на месте, поднимаю движок заново…");
            var ok = await engine.RestartAsync().ConfigureAwait(false);
            if (ok && !engine.PackageMissing)
            {
                log("Установка голоса: готово, голос работает.");
                return true;
            }

            // Частая причина: пакет стоит в одном Python, а движок запускается другим.
            log("Установка голоса: пакет есть, но движок всё ещё не видит silero-tts.");
            log($"Установка голоса: pip ставил в «{exe}», движок запускался через «{engine.PythonUsed}».");
            log("Установка голоса: укажите верный Python в config.json → voice.python.");
            return false;
        }
        catch (Exception e)
        {
            log("Установка голоса: ошибка — " + e.Message);
            return false;
        }
    }

    /// Открыть официальную страницу загрузки Python (уровень 1 из §9.1 ТЗ: без тихой установки).
    public static void OpenDownloadPage(string url, Action<string> log)
    {
        var link = string.IsNullOrWhiteSpace(url) ? "https://www.python.org/downloads/windows/" : url;
        try
        {
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
            log("Python: открыта страница загрузки. При установке отметьте «Add python.exe to PATH» и «pip».");
        }
        catch (Exception e)
        {
            log("Python: не удалось открыть страницу загрузки — " + e.Message + ". Адрес: " + link);
        }
    }
}
