using System.Globalization;
using Android.Content;
using Android.Media;
using GoEngine.App.Rendering;
using GoEngine.App.Services.Logging;

namespace GoEngine.App.Android;

/// <summary>Звук ходов на Android: <c>SoundPool</c> играет загруженный WAV.</summary>
/// <remarks>
/// <c>SoundPool</c> — единственный звуковой API Android, пригодный для коротких частых звуков:
/// он держит готовый образец в памяти и играет его без задержки, тогда как <c>MediaPlayer</c>
/// создаётся под одну длинную запись и на каждый ход не годится.
/// Играть из памяти <c>SoundPool</c> не умеет: образец берётся из ресурса, файла или дескриптора,
/// поэтому байты WAV кладутся в кэш приложения — он всегда доступен на запись и чистится
/// системой. Файл пишется один раз на тембр: имя выводится из содержимого.
/// Сбои (нет места, отказ звуковой подсистемы) молча пропускаются — так записано в контракте
/// <see cref="ISoundPlayer"/>: звук не может уронить игру.
/// Проигрыватель освобождается при пересоздании активности и выходе: <c>SoundPool</c> держит
/// нативные ресурсы, и без <see cref="Dispose"/> они утекали бы на каждой пересборке интерфейса.
/// </remarks>
public sealed class AndroidSoundPlayer : ISoundPlayer, IDisposable
{
    /// <summary>Проигрыватель Android: создаётся один раз на всё приложение.</summary>
    private readonly SoundPool _pool;

    /// <summary>Каталог кэша приложения: <c>null</c> — система не дала каталог, звука не будет.</summary>
    private readonly string? _cacheDirectory;

    /// <summary>Загруженные образцы: имя файла — свёртка содержимого, значение — идентификатор звука.</summary>
    private readonly Dictionary<string, int> _sounds = [];

    /// <summary>Замок: звуки приходят из фоновых задач и могут совпасть по времени.</summary>
    private readonly object _gate = new();

    /// <summary>Проигрыватель освобождён: повторный вызов <see cref="Play"/> и <see cref="Dispose"/> безопасен.</summary>
    private bool _disposed;

    /// <summary>Создаёт проигрыватель для приложения.</summary>
    /// <param name="context">Контекст приложения: из него берётся каталог кэша.</param>
    public AndroidSoundPlayer(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _cacheDirectory = context.CacheDir?.AbsolutePath;

        // Атрибуты обязательны начиная с API 21: без них звук попадает в общий поток «системных»
        // и телефон вправе его приглушить или проиграть не той громкостью.
        var attributes = new AudioAttributes.Builder()!
            .SetUsage(AudioUsageKind.Game)!
            .SetContentType(AudioContentType.Sonification)!
            .Build()!;

        // Один поток: одновременно два стука не нужны, а новый звук обрывает предыдущий — ровно
        // то, что нужно при быстрых ходах.
        _pool = new SoundPool.Builder()!
            .SetMaxStreams(1)!
            .SetAudioAttributes(attributes)!
            .Build()!;
    }

    /// <inheritdoc />
    public void Play(ReadOnlyMemory<byte> wav)
    {
        if (wav.IsEmpty || string.IsNullOrWhiteSpace(_cacheDirectory))
        {
            return;
        }

        try
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                // Громкость 1 — «как записано»: сам звук синтезирован тихим, отдельной ручки
                // громкости в приложении нет. Замок держится и вокруг Play: освобождение пула
                // в Dispose не должно застать проигрывание врасплох.
                _ = _pool.Play(Load(wav), 1f, 1f, 0, 0, 1f);
            }
        }
        catch (Exception)
        {
            // Молча и осознанно (AGENTS.md, п. 11 требует обоснования): обещание ISoundPlayer —
            // звук не может уронить игру. Сюда попадают отказ звуковой подсистемы и недоступный
            // кэш; сообщать о них игроку нечем, а писать в лог из звука нельзя: лог — это файл,
            // и его отказ снова приведёт сюда. Тихо пропущенный звук честнее упавшего хода.
        }
    }

    /// <summary>Освобождает <c>SoundPool</c> и загруженные образцы.</summary>
    /// <remarks>
    /// Повторный вызов ничего не делает: активность может уничтожиться после пересоздания,
    /// когда новый проигрыватель уже создан. Отказ освобождения не выпускается наружу — это
    /// завершение активности, и падать из-за звука нельзя; причина уходит в отчёт о сбое.
    /// </remarks>
    public void Dispose()
    {
        Exception? failure = null;

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _sounds.Clear();

            try
            {
                _pool.Release();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                failure = exception;
            }

            try
            {
                _pool.Dispose();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                failure ??= exception;
            }
        }

        if (failure is not null)
        {
            _ = CrashReporter.Report(failure, "AndroidSoundPlayer.Dispose");
        }
    }

    /// <summary>Загружает звук в <c>SoundPool</c> и возвращает его идентификатор.</summary>
    /// <param name="wav">Байты WAV.</param>
    /// <returns>Идентификатор звука в <c>SoundPool</c>.</returns>
    /// <remarks>
    /// Загрузка идёт фоном: первый такой же звук может не успеть сыграть, зато второй и все
    /// следующие звучат сразу. Ждать загрузку на каждом ходу нельзя — это задержка хода.
    /// </remarks>
    private int Load(ReadOnlyMemory<byte> wav)
    {
        var name = ContentName(wav);

        lock (_gate)
        {
            if (_sounds.TryGetValue(name, out var known))
            {
                return known;
            }

            var path = Path.Combine(_cacheDirectory!, name + ".wav");
            File.WriteAllBytes(path, wav.ToArray());

            var sound = _pool.Load(path, 1);
            _sounds[name] = sound;

            return sound;
        }
    }

    /// <summary>Свёртка содержимого: одинаковый WAV — одно и то же имя файла.</summary>
    /// <param name="wav">Байты WAV.</param>
    /// <returns>Шестнадцать шестнадцатеричных цифр (FNV-1a).</returns>
    private static string ContentName(ReadOnlyMemory<byte> wav)
    {
        var hash = 0xcbf2_9ce4_8422_2325UL;

        foreach (var value in wav.Span)
        {
            hash = (hash ^ value) * 0x0000_0100_0000_01b3UL;
        }

        return hash.ToString("x16", CultureInfo.InvariantCulture);
    }
}
