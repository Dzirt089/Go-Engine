namespace GISMT.NationalCatalog.Domain.AggregationModels.ProductCards;

/// <summary>
/// Бизнес-статус самой карточки товара в НК (good_detailed_status)
/// </summary>
public sealed class ProductStatus : Enumeration
{
	/// <summary>
	/// Черновик
	/// </summary>
	public readonly static ProductStatus Draft = new(1, nameof(Draft), "Черновик");

	/// <summary>
	/// На модерации
	/// </summary>
	public readonly static ProductStatus Moderation = new(2, nameof(Moderation), "На модерации");

	/// <summary>
	/// Требует изменений (ошибки при модерации)
	/// </summary>
	public readonly static ProductStatus Errors = new(3, nameof(Errors), "Требует изменений (ошибки при модерации)");

	/// <summary>
	/// Ожидает подписания.
	/// </summary>
	public readonly static ProductStatus NotSigned = new(4, nameof(NotSigned), "Ожидает подписания.");

	/// <summary>
	/// Опубликована
	/// </summary>
	public readonly static ProductStatus Published = new(5, nameof(Published), "Опубликована");

	/// <summary>
	/// Архивная
	/// </summary>
	public readonly static ProductStatus Archived = new(6, nameof(Archived), "Архивная");

	private ProductStatus() { }
	public ProductStatus(int id, string name, string descriptions) : base(id, name, descriptions) { }
}
