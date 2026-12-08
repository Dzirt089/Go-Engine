namespace GISMT.NationalCatalog.Persistence.Repositories;

public class ProductCardRepository : IProductCardRepository
{
	private readonly GISMTDbContext _dbContext;

	public ProductCardRepository(GISMTDbContext dbContext)
	{
		_dbContext = dbContext;
	}

	public async Task AddAsync(ProductCard productCard, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(productCard);
		await _dbContext.ProductCards.AddAsync(productCard, token);
	}

	public async Task AddRangeAsync(IReadOnlyList<ProductCard> productCards, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(productCards);
		await _dbContext.ProductCards.AddRangeAsync(productCards, token);
	}

	public async Task<IReadOnlyList<ProductCard>> GetAllAsync(CancellationToken token = default)
	{
		var productCards = await _dbContext.ProductCards
			.AsSplitQuery()
			.Include(_ => _.Attributes)
			.Include(_ => _.IdentifiedBy)
			.ToListAsync(token);

		return productCards;
	}

	public async Task<bool> ExistsByArticleAsync(Article article, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(article);
		return await _dbContext.ProductCards
			.AsNoTracking()
			.AnyAsync(_ => _.Article == article, token);
	}

	public async Task<ProductCard?> GetByArticleAsync(Article article, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(article);
		var productCard = await _dbContext.ProductCards
			.AsSplitQuery()
			.Include(_ => _.Attributes)
			.Include(_ => _.IdentifiedBy)
			.FirstOrDefaultAsync(_ => _.Article == article, token);

		return productCard;
	}

	public async Task<ProductCard?> GetByFeedIdAsync(FeedId feedId, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(feedId);
		var productCard = await _dbContext.ProductCards
			.AsSplitQuery()
			.Include(_ => _.Attributes)
			.Include(_ => _.IdentifiedBy)
			.FirstOrDefaultAsync(_ => _.FeedId == feedId, cancellationToken);

		return productCard;
	}

	public async Task<ProductCard?> GetByGtinAsync(Gtin gtin, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(gtin);
		var productCard = await _dbContext.ProductCards
			.AsSplitQuery()
			.Include(_ => _.Attributes)
			.Include(_ => _.IdentifiedBy)
			.FirstOrDefaultAsync(_ => _.Gtin == gtin, token);

		return productCard;
	}

	public async Task<ProductCard?> GetByIdAsync(int id, CancellationToken token = default)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id, nameof(id));
		var productCard = await _dbContext.ProductCards
			.AsSplitQuery()
			.Include(_ => _.Attributes)
			.Include(_ => _.IdentifiedBy)
			.FirstOrDefaultAsync(_ => _.Id == id, token);

		return productCard;
	}

	public async Task<ProductCard?> GetByIdAsync(GoodId goodId, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(goodId);
		var productCard = await _dbContext.ProductCards
			.AsSplitQuery()
			.Include(_ => _.Attributes)
			.Include(_ => _.IdentifiedBy)
			.FirstOrDefaultAsync(_ => _.GoodId == goodId, token);

		return productCard;
	}

	public async Task<ProductCard?> GetByIdOrderAsync(OrderId orderId, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(orderId);
		var productCard = await _dbContext.ProductCards
			.AsSplitQuery()
			.Include(_ => _.Attributes)
			.Include(_ => _.IdentifiedBy)
			.FirstOrDefaultAsync(_ => _.OrderId == orderId, token);

		return productCard;
	}

	public async Task<IReadOnlyList<ProductCard>> GetByStatusAsync(ProductStatus status, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(status);

		var productCards = await _dbContext.ProductCards
			.AsSplitQuery()
			.Include(_ => _.Attributes)
			.Include(_ => _.IdentifiedBy)
			.Where(_ => _.Status == status)
			.ToListAsync(token);

		return productCards;
	}

	public async Task UpdateAsync(ProductCard newProductCard, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(newProductCard);

		// UoW: если сущность уже отслеживается этим DbContext, повторный Update не нужен —
		// SaveChanges сам сохранит изменения. Update вызывается только для отсоединённых сущностей,
		// чтобы не помечать весь граф как Modified без необходимости.
		var isTracking = _dbContext.ChangeTracker.Entries<ProductCard>()
			.Any(_ => ReferenceEquals(_.Entity, newProductCard));

		if (!isTracking)
			_dbContext.ProductCards.Update(newProductCard);
	}
}