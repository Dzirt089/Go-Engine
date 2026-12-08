

namespace GISMT.NationalCatalog.Domain.AggregationModels.FeedJobs;

/// <summary>
/// Задание по мониторингу обработки фида Честного Знака (feed_id).
/// Статусная модель мониторинга: Processing/Received → повторные проверки до терминального
/// Moderated/Rejected/Signed. Lease (<see cref="LockedUntilUtc"/>) защищает от двойного
/// опроса при нескольких экземплярах приложения.
/// </summary>
public sealed class FeedJob : Entity, IAggregateRoot
{
	private readonly List<FeedError> _errors = [];

	private FeedJob() { } // Для EF Core	
	public FeedId FeedId { get; private set; }

	public int? ProductCardId { get; private set; }

	public FeedStatus FeedStatus { get; private set; }

	public DateTime? NextCheckAtUtc { get; private set; }

	public Guid? LeaseId { get; private set; }

	/// <summary>Версия строки (SQL Server rowversion) для оптимистичной блокировки.
	/// Обновляется БД автоматически при каждом UPDATE; домен её не изменяет.</summary>
	public byte[] RowVersion { get; set; } = [];

	/// <summary>
	/// Момент истечения lease захвата задания worker'ом (claim).
	/// </summary>
	public DateTime? LockedUntilUtc { get; private set; }

	public int CheckCount { get; private set; } = 0;
	public DateTime? ReceivedAtUtc { get; private set; }
	public DateTime? StatusUpdatedAtUtc { get; private set; }

	/// <summary>
	/// Чистый список ошибок. Домен не знает, откуда они взялись (из "item" или "error_details").
	/// </summary>
	public IReadOnlyList<FeedError> Errors => _errors.AsReadOnly();

	public static FeedJob Create(long feedId, int? productCardId)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(feedId, nameof(feedId));
		return new FeedJob()
		{
			FeedId = FeedId.Create(feedId),
			FeedStatus = FeedStatus.Processing,
			ReceivedAtUtc = DateTime.UtcNow,

			ProductCardId = productCardId == null
				? null
				: productCardId <= 0
				? null
				: productCardId.Value
		};
	}

	public void UpdateStatus(FeedStatus newStatus, DateTime? statusUpdatedAtUtc, IEnumerable<FeedError>? errors)
	{
		ArgumentNullException.ThrowIfNull(newStatus, nameof(newStatus));

		FeedStatus = newStatus;
		StatusUpdatedAtUtc = statusUpdatedAtUtc ?? DateTime.UtcNow;

		_errors.Clear();
		if (errors is not null && errors.Any())
			_errors.AddRange(errors);
	}

	public void ScheduleNextCheck()
	{
		CheckCount++;

		int delay = CheckCount switch
		{
			1 => 1,
			2 => 10,
			3 => 30,
			_ => 360
		};
		NextCheckAtUtc = DateTime.UtcNow.AddMinutes(delay);
	}

	public void StopChecking()
	{
		bool isTerminal = FeedStatus is not null
			&& (FeedStatus.Equals(FeedStatus.Moderated)
				|| FeedStatus.Equals(FeedStatus.Rejected)
				|| FeedStatus.Equals(FeedStatus.Signed));

		if (!isTerminal)
			throw new DomainException($"Остановка проверок допустима только для терминальных статусов фида. Текущий статус: '{FeedStatus}'.");

		NextCheckAtUtc = null;
		LockedUntilUtc = null;
		LeaseId = null;
	}

	/// <summary>
	/// Ручная коррекция статуса и ошибок модератором (например, после исправления данных карточки).
	/// </summary>
	public void ManualUpdateStatus(FeedStatus newStatus, IEnumerable<FeedError>? errors)
	{
		ArgumentNullException.ThrowIfNull(newStatus, nameof(newStatus));
		UpdateStatus(newStatus, StatusUpdatedAtUtc, errors);
	}

	/// <summary>
	/// Немедленно поставить задачу в очередь на проверку: сбросить аренду и время следующей проверки,
	/// чтобы <c>FeedStatusMonitorWorker</c> забрал её в ближайшем цикле.
	/// </summary>
	public void ForceCheckNow()
	{
		NextCheckAtUtc = DateTime.UtcNow;
		LeaseId = null;
		LockedUntilUtc = null;
	}

	/// <summary>
	/// Захватить задание (claim): установить lease, исключающий обработку другим worker'ом.
	/// </summary>
	public void AcquireLease(DateTime lockedUntilUtc, Guid newLeaseId)
	{
		if (lockedUntilUtc <= DateTime.UtcNow)
			throw new DomainException(
				"Lease должен находиться в будущем.");

		if (newLeaseId == Guid.Empty)
			throw new DomainException(
				"LeaseId не может быть пустым.");

		LeaseId = newLeaseId;
		LockedUntilUtc = lockedUntilUtc;
	}

	/// <summary>
	/// Отложить следующую проверку на заданный интервал (без увеличения счётчика попыток).
	/// Используется при временных ошибках API, чтобы не «долбить» внешний сервис.
	/// </summary>
	public void PostponeCheck(TimeSpan retryDelayOnError)
	{
		NextCheckAtUtc = DateTime.UtcNow.Add(retryDelayOnError);
	}
}