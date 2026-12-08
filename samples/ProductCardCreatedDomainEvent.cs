namespace GISMT.NationalCatalog.Domain.AggregationModels.ProductCards.DomainEvents;

[OutboxEventName("product-card-created.v1")]
public sealed record ProductCardCreatedDomainEvent(string Article) : INotification;


