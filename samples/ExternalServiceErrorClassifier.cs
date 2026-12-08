using GISMT.Shared.Domain.Results;

namespace GISMT.Shared.Domain.Root.Exceptions;

/// <summary>
/// Единая точка классификации ошибок внешних сервисов (ЧЗ).
/// Сопоставляет <see cref="IResult"/> транспортного слоя с доменным исключением,
/// чтобы правило «retry или нет» существовало ровно в одном месте, а не копировалось
/// по хендлерам (что ранее приводило к попаданию 400 в retry-ветку).
/// </summary>
public static class ExternalServiceErrorClassifier
{
	/// <summary>
	/// Является ли HTTP-код временной (retryable) ошибкой:
	/// 408 Request Timeout, 425 Too Early, 429 Too Many Requests, 5xx.
	/// </summary>
	public static bool IsRetryable(int? statusCode) =>
		statusCode is 408 or 425 or 429 or >= 500;

	/// <summary>
	/// Сопоставить неуспешный <see cref="IResult"/> с корректным доменным исключением.
	/// </summary>
	/// <param name="result">Неуспешный результат операции.</param>
	/// <param name="context">Контекст для сообщения об ошибке (что именно выполняли).</param>
	/// <returns>
	/// <see cref="RetryableExternalServiceException"/> для 408/425/429/5xx;
	/// <see cref="ExternalBusinessException"/> для 4xx (кроме 408/425/429) и null-кода
	/// (ошибка контракта/парсинга — повтор вслепую бессмыслен).
	/// </returns>
	public static Exception Map(IResult result, string context)
	{
		ArgumentNullException.ThrowIfNull(result);

		if (result.IsSuccess)
			throw new InvalidOperationException("Классификация ошибок применима только к неуспешному Result.");

		var message = string.IsNullOrWhiteSpace(context)
			? result.ErrorMessage ?? "Неизвестная ошибка внешнего сервиса"
			: $"{context}: {result.ErrorMessage ?? "Неизвестная ошибка внешнего сервиса"}";

		if (IsRetryable(result.ErrorCode))
			return new RetryableExternalServiceException(message);

		return new ExternalBusinessException(message);
	}
}