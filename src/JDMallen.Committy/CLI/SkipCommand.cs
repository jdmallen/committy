using System.CommandLine;

namespace JDMallen.Committy;

/// <summary>
/// <c>committy skip</c>: arms, cancels or reports the one-shot skip
/// (<see cref="SkipSentinel" />) for the next commit in this repository.
/// </summary>
public static class SkipCommand
{
	public static Command Build()
	{
		var cancelOption = new Option<bool>("--cancel")
		{
			Description = "Cancel an armed skip",
		};
		var statusOption = new Option<bool>("--status")
		{
			Description = "Show whether a skip is armed",
		};

		var command = new Command(
			"skip",
			"Skip committy for the next commit in this repository (worktree)")
		{
			cancelOption,
			statusOption,
		};

		command.Validators.Add(result =>
		{
			if (result.GetValue(cancelOption) && result.GetValue(statusOption))
			{
				result.AddError("Use --cancel or --status, not both.");
			}
		});

		command.SetAction((parseResult, cancellationToken) =>
			CommandErrors.HandleAsync(
				() =>
					RunAsync(
						parseResult.GetValue(cancelOption),
						parseResult.GetValue(statusOption),
						Console.Out,
						cancellationToken),
				cancellationToken));

		return command;
	}

	/// <param name="cancel">Disarm instead of arming.</param>
	/// <param name="status">Only report; change nothing.</param>
	/// <param name="output">Where to write the result.</param>
	/// <param name="cancellationToken">Cancels the git run.</param>
	/// <returns>0; outside a repository, throws for
	/// <see cref="CommandErrors" /> to report.</returns>
	public static async Task<int> RunAsync(
		bool cancel,
		bool status,
		TextWriter output,
		CancellationToken cancellationToken = default)
	{
		if (status)
		{
			await output.WriteLineAsync(
				await SkipSentinel.IsArmedAsync(cancellationToken)
					? "A skip is armed: committy will skip the next commit."
					: "No skip is armed.",
				cancellationToken);

			return 0;
		}

		if (cancel)
		{
			await output.WriteLineAsync(
				await SkipSentinel.DisarmAsync(cancellationToken)
					? "Skip cancelled: committy will run on the next commit."
					: "No skip was armed; nothing to cancel.",
				cancellationToken);

			return 0;
		}

		await SkipSentinel.ArmAsync(cancellationToken);
		await output.WriteLineAsync(
			"✓ Committy will skip the next commit here. Undo with `committy skip --cancel`.",
			cancellationToken);

		return 0;
	}
}
