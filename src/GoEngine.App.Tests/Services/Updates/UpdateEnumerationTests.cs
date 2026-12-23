using GoEngine.App.Services.Updates;
using GoEngine.App.ViewModels;
using GoEngine.Core;

namespace GoEngine.App.Tests;

/// <summary>Этапы и итоги обновления ищутся как элементы <see cref="Enumeration"/>.</summary>
/// <remarks>
/// Элементы перечисления собираются по публичным статическим свойствам: поля в реестр не попадают,
/// и <c>FromName</c>/<c>FromId</c> бросали исключение. Проверка держит форму объявления.
/// </remarks>
public sealed class UpdateEnumerationTests
{
    [Fact]
    public void ИтогОбновления_Ищется_ПоИмени_И_Номеру()
    {
        Assert.Same(UpdateStatus.UpToDate, Enumeration.FromName<UpdateStatus>("Актуальная версия"));
        Assert.Same(UpdateStatus.Available, Enumeration.FromId<UpdateStatus>(1));
    }

    [Fact]
    public void ЭтапОбновления_Ищется_ПоИмени_И_Номеру()
    {
        Assert.Same(UpdateStage.Downloading, Enumeration.FromName<UpdateStage>("Скачивание"));
        Assert.Same(UpdateStage.Failed, Enumeration.FromId<UpdateStage>(6));
    }
}
