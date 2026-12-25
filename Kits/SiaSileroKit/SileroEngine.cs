/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SiaSileroKit;

/// Процесс движка Silero: поднять, спросить состояние, погасить.
/// Всё, что здесь есть, перенесено из SiaTaskRunAvl 0.1.80 дословно, с заменой _log на делегат.
internal sealed class SileroEngine : IDisposable
{
    private readonly SileroOptions _o;
    private readonly Action<string> _log;
    private Process? _process;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SileroEngine(SileroOptions options, Action<string> log)
    {
        _o = options;
        _log = log;
    }

    public bool Ready { get; private set; }
    public string Model { get; private set; } = "";
    public string PythonUsed { get; private set; } = "";
    public bool PackageMissing { get; private set; }

    public event Action? PackageMissingDetected;

    private string BaseUrl => $"http://127.0.0.1:{_o.EnginePort}";

    public static bool PortOpen(int port)
    {
        try
        {
            using var c = new TcpClient();
            var task = c.ConnectAsync("127.0.0.1", port);
            if (!task.Wait(1200)) return false;
            return c.Connected;
        }
        catch
        {
            return false;
        }
    }

    /// Поднять движок, если порт ещё закрыт. Ошибки — в журнал, без падения программы.
    public async Task<bool> EnsureAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (PortOpen(_o.EnginePort))
            {
                Ready = true;
                await ProbeAsync().ConfigureAwait(false);
                return true;
            }

            var python = PythonLocator.Resolve(_o.Python);
            if (python is null)
            {
                _log("Голос: Python не найден. Установите Python или укажите путь в config.json → voice.python.");
                return false;
            }
            if (!string.Equals(python, _o.Python, StringComparison.OrdinalIgnoreCase))
            {
                _log($"Голос: беру Python из системы — {python}");
            }
            PythonUsed = python;

            var serve = _o.ServePy;
            if (!File.Exists(serve))
            {
                _log($"Голос: не найден движок {serve}");
                return false;
            }

            try
            {
                var psi = new ProcessStartInfo(python)
                {
                    WorkingDirectory = _o.EngineDirFull,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                };
                psi.ArgumentList.Add(serve);
                psi.ArgumentList.Add(_o.EnginePort.ToString());
                psi.Environment["PYTHONIOENCODING"] = "utf-8";
                psi.Environment["PYTHONUTF8"] = "1";
                // Движок не должен оставлять __pycache__ в папке программы — он попадал в архив.
                psi.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
                // Модели — из общей папки программы (одна на все программы с озвучкой).
                psi.Environment["SILERO_MODELS_DIR"] = _o.ModelsDirFull;

                _log($"движок: запускаю {python} — {serve} (порт {_o.EnginePort})");
                _process = Process.Start(psi);

                // Ошибки движка (нет torch, нет модели) пишем в журнал — иначе «дома молчит» без причины.
                if (_process is not null)
                {
                    var err = _process.StandardError;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            string? line;
                            var shown = 0;
                            while ((line = await err.ReadLineAsync().ConfigureAwait(false)) is not null)
                            {
                                // Полный трейс не нужен: первые строки и последняя с типом ошибки.
                                if (shown < 6 && line.Trim().Length > 0)
                                {
                                    _log("движок: " + line.Trim());
                                    if (line.Contains("No module named", StringComparison.OrdinalIgnoreCase))
                                    {
                                        MarkPackageMissing();
                                    }
                                    shown++;
                                }
                            }
                        }
                        catch { }
                    });
                }

                // Модель грузится 40–60 с при первом запуске — ждём терпеливо, до трёх минут.
                for (var i = 0; i < 180; i++)
                {
                    await Task.Delay(1000).ConfigureAwait(false);
                    if (PortOpen(_o.EnginePort))
                    {
                        Ready = true;
                        _log("Голос Silero готов.");
                        await ProbeAsync().ConfigureAwait(false);
                        return true;
                    }
                    if (_process is { HasExited: true })
                    {
                        _log($"Голос: движок завершился с кодом {_process.ExitCode} — скорее всего в Python нет пакета silero-tts или torch.");
                        return false;
                    }
                }
                _log("Голос: движок не поднялся за 180 секунд.");
            }
            catch (Exception e)
            {
                _log("Голос: движок не запустился — " + e.Message);
            }
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// Перезапустить движок (после установки пакета) — без перезапуска программы.
    /// Гасим ЛЮБОЙ движок на нашем порту: он мог остаться от прошлой версии и работать
    /// с другим Python, где пакета нет (грабли 0.1.65).
    public async Task<bool> RestartAsync()
    {
        Stop();
        for (var i = 0; i < 12; i++)
        {
            if (!PortOpen(_o.EnginePort)) break;
            await Task.Delay(500).ConfigureAwait(false);
        }
        Ready = false;
        PackageMissing = false;
        return await EnsureAsync().ConfigureAwait(false);
    }

    /// Спросить у движка, что у него с моделями и нет ли ошибки.
    /// Если выбранной модели на диске нет — переключаемся на ту, что есть.
    public async Task ProbeAsync()
    {
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            using var resp = await http.GetAsync(BaseUrl + "/api/info").ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return;

            var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var files = new List<string>();
            if (root.TryGetProperty("models", out var models) &&
                models.TryGetProperty("files", out var list) &&
                list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    var name = item.GetString();
                    if (!string.IsNullOrWhiteSpace(name)) files.Add(name!);
                }
            }

            var err = root.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String
                ? e.GetString()
                : null;

            var engineModel = root.TryGetProperty("model", out var mCur) && mCur.ValueKind == JsonValueKind.String
                ? mCur.GetString()
                : null;
            if (!string.IsNullOrWhiteSpace(engineModel)) Model = engineModel!;

            _log($"движок: просим модель {_o.Model}" +
                 (string.IsNullOrWhiteSpace(engineModel) ? "" : $", движок сейчас на {engineModel}") +
                 $", файлов моделей {files.Count}" +
                 (files.Count > 0 ? $" ({string.Join(", ", files)})" : "") +
                 (string.IsNullOrWhiteSpace(err) ? "" : $", ошибка: {err}"));

            // Движок жив, но пакета нет — это тот же случай, что и 500 при синтезе.
            if (!string.IsNullOrWhiteSpace(err) && err!.Contains("No module named", StringComparison.OrdinalIgnoreCase))
            {
                MarkPackageMissing();
            }

            if (files.Count > 0 && !files.Any(f => f.StartsWith(_o.Model, StringComparison.OrdinalIgnoreCase)))
            {
                var alt = files[0].Replace("_ru_ru.pt", "").Replace(".pt", "");
                _log($"движок: модели «{_o.Model}» нет в папке, переключаюсь на «{alt}»");
                Model = alt;
            }
        }
        catch (Exception ex)
        {
            _log("движок: не удалось спросить /api/info — " + ex.Message);
        }
    }

    public void MarkPackageMissing()
    {
        if (PackageMissing) return;
        PackageMissing = true;
        PackageMissingDetected?.Invoke();
    }

    /// Погасить движок. Просим выйти, даже если запускали не мы.
    public void Stop()
    {
        try
        {
            using var c = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            c.PostAsync(BaseUrl + "/api/shutdown", new System.Net.Http.StringContent("", System.Text.Encoding.UTF8, "application/json"))
                .Wait(2000);
        }
        catch { }

        try { _process?.Kill(true); } catch { }
        _process = null;
        Ready = false;
    }

    public void Dispose()
    {
        Stop();
        _gate.Dispose();
    }
}
