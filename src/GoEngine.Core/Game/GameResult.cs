namespace GoEngine.Core;

/// <summary>Итог завершённой партии.</summary>
/// <param name="Status">Как завершилась партия.</param>
/// <param name="Score">Счёт партии или <c>null</c>, если партия закончилась сдачей.</param>
/// <param name="Winner">Победитель или <c>null</c>, если победитель ещё не определён.</param>
/// <param name="Reason">Причина завершения словами или <c>null</c>, если причина видна из <paramref name="Status"/>.</param>
/// <remarks>
/// Счёт по китайским правилам (<c>GO_RULES.md</c>, п. 9) считается только тогда, когда партия
/// дошла до подсчёта: после двух пасов, по лимиту ходов или по согласию сторон. При сдаче счёта нет.
/// Это площадной <see cref="Score"/>; основной японский счёт с пленными и согласованными мёртвыми —
/// <see cref="FinalScore"/> и <see cref="Endgame.Finalize(Board, IReadOnlyCollection{Point}, Komi, int, int, ScoringRule)"/>.
/// </remarks>
public readonly record struct GameResult(GameStatus Status, Score? Score, StoneColor? Winner, string? Reason);
