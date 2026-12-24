namespace GoEngine.App.Services.Updates;

/// <summary>Файл обновления для одной платформы.</summary>
/// <param name="Name">Имя файла, под которым его сохраняет приложение.</param>
/// <param name="Url">Прямая ссылка на файл.</param>
/// <param name="Size">Размер в байтах; должен быть положительным и не превышать предел загрузки.</param>
/// <param name="Sha256">Ожидаемая контрольная сумма SHA-256: 64 шестнадцатеричных символа.</param>
public sealed record UpdateAsset(string Name, string Url, long Size, string Sha256);
