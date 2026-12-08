namespace GISMT.NationalCatalog.Domain.AggregationModels.ProductCards;

/// <summary>
/// Карточка товара (ProductCard) — корень агрегата для работы с карточкой Национального каталога.
/// </summary>
public sealed class ProductCard : Entity, IAggregateRoot
{
	private readonly List<GoodAttrRequest> _attributes = [];
	private readonly List<CategoryId> _categories = [];
	private readonly List<ProductStatus> _statuses = [];

	private ProductCard() { } // Для EF Core

	public OrderId? OrderId { get; private set; }

	public GoodId? GoodId { get; private set; }

	/// <summary>
	/// GTIN (14 цифр).
	/// У черновика карточки может отсутствовать — присваивается после ответа Честного Знака.
	/// </summary>
	public Gtin? Gtin { get; private set; }

	/// <summary>
	/// Код ТН ВЭД (10 цифр).
	/// </summary>
	public TnvedCode? TnvedCode { get; private set; }

	/// <summary>
	/// Товарный знак (бренд).
	/// </summary>
	public Brand? Brand { get; private set; }

	/// <summary>
	/// Наименование товара.
	/// </summary>
	public Name Name { get; private set; }

	/// <summary>
	/// Артикул товара.
	/// </summary>
	public Article Article { get; private set; }

	/// <summary>
	/// Вид продукции товара («радиоэлектронная продукция», «пожарная безопасность» и т.д.)
	/// </summary>
	public ProductGroup? ProductGroup { get; private set; }

	/// <summary>
	/// Признак отправки товара на модерацию
	/// </summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item> true — товар отправляется на модерацию, карточка создаётся в статусе «На модерации»;</item>
	/// <item> false или не указан — товар на модерацию не отправляется, карточка создаётся в статусе «Черновик»</item>
	/// </list>
	/// </remarks>
	public bool? IsModeration { get; private set; }

	/// <summary>
	/// Категории товара. API допускает множественные категории на карточку.
	/// </summary>
	public IReadOnlyList<CategoryId> Categories => _categories.AsReadOnly();

	/// <summary>
	/// Статус карточки.
	/// </summary>
	public ProductStatus? Status { get; private set; }

	/// <summary>
	/// Массив текущих статусов карточки товара
	/// </summary>
	public IReadOnlyList<ProductStatus> DetailedStatus => _statuses.AsReadOnly();

	/// <summary>
	/// Атрибуты товара.
	/// </summary>
	public IReadOnlyList<GoodAttrRequest> Attributes => _attributes.AsReadOnly();

	/// <summary>
	/// Информация об упаковках (identified_by). У черновика может отсутствовать —
	/// заполняется из шаблона перед отправкой в Честный Знак.
	/// </summary>
	public IdentifiedBy? IdentifiedBy { get; private set; }

	/// <summary>
	/// ID операции/пакета, который вы отправили в НК (после отправки на создание/обновление).
	/// </summary>
	public FeedId? FeedId { get; private set; }

	/// <summary>Версия строки (SQL Server rowversion) для оптимистичной блокировки.
	/// Обновляется БД автоматически при каждом UPDATE; домен её не изменяет.</summary>
	public byte[] RowVersion { get; set; } = [];

	/// <summary>
	/// Создать новую карточку товара для радиоэлектронной продукции.
	/// </summary>
	public static ProductCard Create(
		Article article,
		Name name,
		bool isModeration)
	{
		ArgumentNullException.ThrowIfNull(article, nameof(article));
		ArgumentNullException.ThrowIfNull(name, nameof(name));

		var brandAndArticle = ClassifyArticle(article);

		var product = new ProductCard
		{
			Article = article,
			Name = name,
			IsModeration = isModeration,
			Brand = brandAndArticle.Brand,
			ProductGroup = brandAndArticle.Group,
			Status = ProductStatus.Draft
		};

		return product;
	}

	private static (Brand Brand, ProductGroup Group) ClassifyArticle(Article article)
	{
		// Префикс артикулов группы «пожарная безопасность».	
		const string FireSafetyPrefix = "1277";
		// Префикс артикулов группы «радиоэлектронная продукция».	
		const string RadioElectronicPrefix = "127";

		// 22-й символ (индексация с нуля)
		const int BrandCharIndex = 21;
		// Минимальная длина артикула для определения бренда
		const int MinArticleLength = 22;

		if (article.Value.Length < MinArticleLength)
			throw new DomainException($"Невозможно определить бренд по артикулу '{article.Value}'. Ожидается артикул длиной не менее {MinArticleLength} символов.");

		ProductGroup group = article.Value switch
		{
			_ when article.Value.StartsWith(FireSafetyPrefix, StringComparison.Ordinal) => ProductGroup.FireSafety,
			_ when article.Value.StartsWith(RadioElectronicPrefix, StringComparison.Ordinal) => ProductGroup.RadioElectronic,
			_ => throw new DomainException($"Невозможно определить тип продукции по артикулу '{article.Value}'. Ожидается артикул, начинающийся с '127*'.")
		};

		var charBrand = char.ToUpperInvariant(article.Value[BrandCharIndex]);

		Brand brand = group switch
		{
			_ when group == ProductGroup.RadioElectronic => charBrand switch
			{
				'0' or '1' => Brand.VKT,
				'T' or 'U' => Brand.LuftKon,
				'V' or 'W' => Brand.Kolter,
				_ => throw new DomainException($"Невозможно определить бренд по артикулу '{article.Value}'. Ожидается 22-й символ: '0', '1', 'T', 'U', 'V', 'W'.")
			},

			_ when group == ProductGroup.FireSafety => charBrand switch
			{
				'0' => Brand.VKT,
				'5' => Brand.Kolter,
				'8' => Brand.LuftKon,
				_ => throw new DomainException($"Невозможно определить бренд по артикулу '{article.Value}'. Ожидается 22-й символ: '0', '5' или '8'.")
			},
			_ => throw new DomainException($"Неподдерживаемая группа продукции: {group.Name}")
		};

		return (brand, group);
	}

	/// <summary>
	/// Установить Id продукта для карточки, после успешной регистрации её в НК.
	/// </summary>
	/// <param name="goodId"></param>
	public void SetGoodIdProductCard(long goodId)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(goodId, nameof(goodId));
		GoodId = GoodId.Create(goodId);
	}

	/// <summary>
	/// Установка статуса, полученного из api НК ЧЗ.
	/// </summary>
	public void SetStatusProductCard(string status)
	{
		ArgumentNullException.ThrowIfNullOrWhiteSpace(status, nameof(status));
		var newStatus = ProductStatus.FromName<ProductStatus>(status);
		ArgumentNullException.ThrowIfNull(newStatus, nameof(newStatus));

		Status = newStatus;
	}

	/// <summary>
	/// Установить FeedId (после создания/обновления через API).
	/// </summary>
	/// <param name="feedId"></param>
	public void SetFeedId(FeedId feedId)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(feedId.Id, nameof(feedId.Id));
		FeedId = feedId;
	}

	public void SetFeedIdIsNull()
	{
		FeedId = null;
	}

	/// <summary>
	/// Заменить список атрибутов товара.
	/// </summary>
	public void SetAttributes(IReadOnlyList<GoodAttrRequest> attributes)
	{
		if (attributes is null || attributes.Count == 0)
			throw new DomainException("Товар должен содержать хотя бы один атрибут.");

		_attributes.Clear();
		_attributes.AddRange(attributes);
	}

	/// <summary>
	/// Добавить атрибут к товару.
	/// </summary>
	public void AddAttribute(GoodAttrRequest attribute)
	{
		_attributes.Add(attribute);
	}

	/// <summary>
	/// Удалить атрибут товара по ID.
	/// </summary>
	public void RemoveAttribute(AttributeId attributeId)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attributeId.Id, nameof(attributeId.Id));
		// Equals, а не ==: ValueObject сравнивает по значению только через Equals.
		_attributes.RemoveAll(a => a.AttributeId.Equals(attributeId));
	}

	/// <summary>
	/// Заменить список категорий товара.
	/// </summary>
	public void SetCategories(IReadOnlyList<CategoryId> categories)
	{
		if (categories is null || categories.Count == 0)
			throw new DomainException("Товар должен принадлежать хотя бы одной категории.");

		_categories.Clear();
		_categories.AddRange(categories);
	}

	/// <summary>
	/// Добавить категорию к товару.
	/// </summary>
	public void AddCategory(CategoryId category)
	{
		_categories.Add(category);
	}

	/// <summary>
	/// Удалить категорию товара по ID.
	/// </summary>
	public void RemoveCategory(CategoryId categoryId)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(categoryId.Id, nameof(categoryId.Id));
		_categories.RemoveAll(a => a.Equals(categoryId));
	}

	/// <summary>
	/// Отправить карточку на модерацию: переводит локальный статус в Moderation.
	/// Примечание: локальный статус — отражение намерения; фактическое состояние
	/// карточки в Честном Знаке подтверждается опросом фида (FeedStatusMonitorWorker).
	/// </summary>
	public void SendToModeration()
	{
		if (Status != ProductStatus.Draft)
			throw new DomainException($"Нельзя отправить на модерацию карточку в статусе '{Status}'.");

		Status = ProductStatus.Moderation;
		IsModeration = true;
	}

	/// <summary>
	/// Коррекция модератором основных полей карточки (после отказа Честного Знака).
	/// Поля, которые модератор не меняет, остаются прежними.
	/// </summary>
	public void CorrectCard(
		Name name,
		Article? article,
		string? tnvedCode,
		string? gtin,
		Brand? brand,
		ProductGroup? productGroup,
		bool? isModeration,
		ProductStatus? status,
		IReadOnlyList<long>? categories,
		IdentifiedBy? identifiedBy,
		IReadOnlyList<GoodAttrRequest>? attributes)
	{
		ArgumentNullException.ThrowIfNull(name, nameof(name));

		// Семантика «null = не изменять»: модератор исправляет только те поля,
		// которые реально заполнил. Иначе пустое значение формы затирало бы данные карточки.
		Name = name;
		if (article is not null) Article = article;
		if (!string.IsNullOrWhiteSpace(tnvedCode)) TnvedCode = TnvedCode.Create(tnvedCode);
		if (!string.IsNullOrWhiteSpace(gtin)) Gtin = Gtin.Create(gtin);
		if (brand is not null) Brand = brand;
		if (productGroup is not null) ProductGroup = productGroup;
		if (isModeration.HasValue) IsModeration = isModeration;
		if (status is not null) Status = status;
		if (categories is not null && categories.Count > 0)
			SetCategories(categories.Select(CategoryId.Create).ToList());
		if (identifiedBy is not null) IdentifiedBy = identifiedBy;
		if (attributes is not null && attributes.Count > 0)
			SetAttributes(attributes);
	}

	/// <summary>
	/// Подготовить карточку к повторной отправке в Честный Знак: перевести в «Черновик»,
	/// сбросить FeedId и поставить событие создания, которое подхватит существующий
	/// <see cref="ProductCardCreatedDomainEventHandler"/>. Доступно только для карточек,
	/// требующих исправлений (Errors) или ожидающих подписания (NotSigned).
	/// </summary>
	public void PrepareResend()
	{
		if (Status != ProductStatus.Errors && Status != ProductStatus.NotSigned)
			throw new DomainException($"Повторная отправка доступна только для карточек в статусе '{ProductStatus.Errors.Name}' или '{ProductStatus.NotSigned.Name}'. Текущий статус: '{Status}'.");

		Status = ProductStatus.Draft;
		IsModeration = true;
		FeedId = null;
		AddDomainEvent(new ProductCardCreatedDomainEvent(Article.Value));
	}

	public void SetOrderId(int id)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id, nameof(id));
		OrderId = OrderId.Create(id);
	}

	public void SetGtin(string gtin)
	{
		ArgumentNullException.ThrowIfNullOrWhiteSpace(gtin, nameof(gtin));
		Gtin = Gtin.Create(gtin);
	}

	public void SetTnvedCode(string tnvedCode)
	{
		ArgumentNullException.ThrowIfNullOrWhiteSpace(tnvedCode, nameof(tnvedCode));
		TnvedCode = TnvedCode.Create(tnvedCode);
	}

	public void SetIdentifiedBy(IdentifiedBy identifiedBy)
	{
		ArgumentNullException.ThrowIfNull(identifiedBy, nameof(identifiedBy));
		IdentifiedBy = identifiedBy;
	}

	public void ApplyTemplate(ProductCardTemplate template, string gtin, string name, string article)
	{
		ArgumentNullException.ThrowIfNull(template, nameof(template));
		ArgumentNullException.ThrowIfNullOrWhiteSpace(Brand?.Name, nameof(Brand));
		ArgumentNullException.ThrowIfNullOrWhiteSpace(template?.Group?.Name, nameof(template.Group));

		if (template.TnvedCode is null)
			throw new DomainException($"Для шаблона '{template.Group?.Name}' не задан ТН ВЭД.");
		if (template.IdentifiedBy is null)
			throw new DomainException($"Для шаблона '{template.Group?.Name}' не задан identified_by.");

		SetTnvedCode(template.TnvedCode.Value);
		SetGtin(gtin);

		var identifiedBy = IdentifiedBy.Create(
			packagingCode: gtin,
			identifierType: template.IdentifiedBy.IdentifierType,
			multiplier: template.IdentifiedBy.Multiplier,
			levelPackaging: template.IdentifiedBy.LevelPackaging);
		SetIdentifiedBy(identifiedBy);

		if (template.Group.Equals(ProductGroup.RadioElectronic))
		{
			SetRadioElectronicGroup(template, name, article);
		}
		else if (template.Group.Equals(ProductGroup.FireSafety))
		{
			SetFireSafetyGroup(template, name);
		}
		else
		{
			throw new DomainException("Не известная группа");
		}
	}

	private void SetFireSafetyGroup(ProductCardTemplate template, string name)
	{
		var attributes = new List<GoodAttrRequest>(template.Attributes.Count + 3);
		foreach (var attr in template.Attributes)
		{
			var attribute = GoodAttrRequest.Create(attributeId: attr.AttributeId);
			if (attr.DefaultValue is not null) attribute.SetAttributeValue(attr.DefaultValue.Value);
			if (attr.ValueType is not null) attribute.SetValueTypeItem(attr.ValueType);
			attributes.Add(attribute);
		}

		var attrName = GoodAttrRequest.Create(attributeId: AttributeId.Create(2478)); attrName.SetAttributeValue(name);
		var attrBrand = GoodAttrRequest.Create(attributeId: AttributeId.Create(2504)); attrBrand.SetAttributeValue(Brand.Name);

		attributes.AddRange([attrName, attrBrand]);
		SetAttributes(attributes);

		var categoryIds = template.Categories.Select(CategoryId.Create).ToList();
		SetCategories(categoryIds);
	}

	private void SetRadioElectronicGroup(ProductCardTemplate template, string name, string article)
	{
		var attributes = new List<GoodAttrRequest>(template.Attributes.Count + 3);
		foreach (var attr in template.Attributes)
		{
			var attribute = GoodAttrRequest.Create(attributeId: attr.AttributeId);
			if (attr.DefaultValue is not null) attribute.SetAttributeValue(attr.DefaultValue.Value);
			if (attr.ValueType is not null) attribute.SetValueTypeItem(attr.ValueType);
			attributes.Add(attribute);
		}

		var attrName = GoodAttrRequest.Create(attributeId: AttributeId.Create(2478)); attrName.SetAttributeValue(name);
		var attrBrand = GoodAttrRequest.Create(attributeId: AttributeId.Create(2504)); attrBrand.SetAttributeValue(Brand.Name);
		var attrArticle = GoodAttrRequest.Create(attributeId: AttributeId.Create(13914));
		attrArticle.SetAttributeValue($"{name} / {article}");
		attrArticle.SetValueTypeItem("Модель / Артикул");

		attributes.AddRange([attrName, attrBrand, attrArticle]);
		SetAttributes(attributes);

		var categoryIds = template.Categories.Select(CategoryId.Create).ToList();
		SetCategories(categoryIds);
	}
}
