using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GISMT.NationalCatalog.Persistence.ModelsConfigurations;

public sealed class ProductCardConfiguration : IEntityTypeConfiguration<ProductCard>
{
	public void Configure(EntityTypeBuilder<ProductCard> builder)
	{
		builder.HasKey(_ => _.Id);
		builder.Property(_ => _.Id).ValueGeneratedOnAdd();

		builder.HasIndex(_ => _.Article).IsUnique();
		builder.HasIndex(_ => _.Gtin).IsUnique().HasFilter("[Gtin] IS NOT NULL");

		builder.Property(_ => _.OrderId)
			.HasConversion(
				_ => _ == null ? (long?)null : _.Id,
				_ => _ == null ? null : OrderId.Create(_.Value))
			.HasColumnName(nameof(OrderId))
			.IsRequired(false);

		builder.Property(_ => _.GoodId)
			.HasConversion(
				_ => _ == null ? (long?)null : _.Id,
				_ => _ == null ? null : GoodId.Create(_.Value))
			.HasColumnName(nameof(GoodId))
			.IsRequired(false);

		builder.Property(_ => _.FeedId)
			.HasConversion(
				_ => _ == null ? (long?)null : _.Id,
				_ => _ == null ? null : FeedId.Create(_.Value))
			.HasColumnName(nameof(FeedId))
			.IsRequired(false);

		builder.Property(_ => _.Gtin) //TODO: Null проверки и установки надо сделать у объяектов, которые могут быть null
			.HasConversion(
				_ => _ == null ? null : _.Value,
				_ => string.IsNullOrWhiteSpace(_) ? null : Gtin.Create(_))
			.HasColumnName(nameof(Gtin));

		builder.Property(_ => _.TnvedCode)
			.HasConversion(
				_ => _ == null ? null : _.Value,
				_ => string.IsNullOrWhiteSpace(_) ? null : TnvedCode.Create(_))
			.HasColumnName(nameof(TnvedCode));

		builder.Property(_ => _.Article)
			.HasConversion(_ => _.Value, _ => Article.Create(_))
			.HasColumnName(nameof(Article));

		builder.Property(_ => _.Name)
			.HasConversion(_ => _.Value, _ => Name.Create(_))
			.HasColumnName(nameof(Name));

		builder.Property(_ => _.Brand)
			.HasConversion(
				_ => _ == null ? null : _.Name,
				_ => string.IsNullOrWhiteSpace(_) ? null : Brand.FromName<Brand>(_))
			.HasColumnName(nameof(Brand));

		builder.Property(_ => _.ProductGroup)
			.HasConversion(
				_ => _ == null ? null : _.Name,
				_ => string.IsNullOrWhiteSpace(_) ? null : ProductGroup.FromName<ProductGroup>(_))
			.HasColumnName(nameof(ProductGroup));

		builder.Property(_ => _.Status)
			.HasConversion(
				_ => _ == null ? null : _.Name,
				_ => string.IsNullOrWhiteSpace(_) ? null : ProductStatus.FromName<ProductStatus>(_))
			.HasColumnName(nameof(ProductStatus));

		builder.Property(_ => _.IsModeration).HasColumnName(nameof(ProductCard.IsModeration));

		builder.Property(_ => _.DetailedStatus)
			.HasConversion(
				JsonValueConverters.CreateEnumerationListConverter<ProductStatus>(),
				JsonValueConverters.CreateListComparer<ProductStatus>())
			.HasField("_statuses")
			.HasColumnName(nameof(ProductCard.DetailedStatus))
			.HasColumnType("nvarchar(max)");

		builder.Property(_ => _.RowVersion).IsRowVersion().HasColumnName(nameof(ProductCard.RowVersion));

		builder.OwnsOne(_ => _.IdentifiedBy, _ =>
		{
			_.ToTable("ProductCardIdentifiedBy");
			_.WithOwner().HasForeignKey("ProductCardId");
			_.Property(_ => _.PackagingCode).HasColumnName(nameof(IdentifiedBy.PackagingCode)).IsRequired(false);
			_.Property(_ => _.IdentifierType).HasColumnName(nameof(IdentifiedBy.IdentifierType)).IsRequired(false);
			_.Property(_ => _.LevelPackaging).HasColumnName(nameof(IdentifiedBy.LevelPackaging)).IsRequired(false);
			_.Property(_ => _.Multiplier).HasColumnName(nameof(IdentifiedBy.Multiplier));
		});

		builder.OwnsMany(_ => _.Attributes, _ =>
		{
			_.ToTable("ProductCardAttributes");
			_.WithOwner().HasForeignKey("ProductCardId");

			_.HasIndex(_ => _.Gtin).IsUnique(false);
			_.HasIndex(_ => _.AttributeId).IsUnique(false);

			_.HasKey(_ => _.Id);
			_.Property(_ => _.Id).ValueGeneratedOnAdd();

			_.Property(_ => _.AttributeId)
			.HasConversion(_ => _.Id, _ => AttributeId.Create(_))
			.HasColumnName(nameof(AttributeId));

			_.Property(_ => _.AttributeValue)
			.HasConversion(
				_ => _ == null ? null : _.Value,
				_ => string.IsNullOrWhiteSpace(_) ? null : AttributeValue.Create(_))
			.HasColumnName(nameof(AttributeValue));

			_.Property(_ => _.ValueType).HasColumnName(nameof(GoodAttrRequest.ValueType)).IsRequired(false);
			_.Property(_ => _.IsDeleteAttribution).HasColumnName(nameof(GoodAttrRequest.IsDeleteAttribution)).IsRequired(false);

			_.Property(_ => _.Gtin)
			.HasConversion(
				_ => _ == null ? null : _.Value,
				_ => string.IsNullOrWhiteSpace(_) ? null : Gtin.Create(_))
			.HasColumnName(nameof(Gtin));
		});


		builder.Property(_ => _.Categories)
				.HasConversion(
					JsonValueConverters.CreateCategoryIdListConverter(),
					JsonValueConverters.CreateListComparer<CategoryId>())
				.HasColumnName(nameof(ProductCard.Categories))
				.HasField("_categories")
				.HasColumnType("nvarchar(max)");
	}
}
