using System.Diagnostics;
using System.Text.RegularExpressions;

namespace JDMallen.Committy;

/// <summary>
/// The global git alias that commits without committy:
/// <c>git cq</c> runs <c>git -c committy.skip=true commit</c>. A <c>-c</c>
/// setting lasts only for that one git run, so the skip never sticks.
/// </summary>
public static partial class GitAlias
{
	/// <summary>"commit quietly"; not a git command.</summary>
	public const string DEFAULT_NAME = "cq";

	/// <summary>What the alias expands to after <c>git</c>.</summary>
	public static string Value
		=> $"-c {CommittyConfigResolver.SKIP_KEY}=true commit";

	/// <summary>
	/// Whether git accepts this as an alias name: letters, digits and dashes.
	/// </summary>
	public static bool IsValidName(string name) => ValidName().IsMatch(name);

	/// <summary>
	/// Sets <c>alias.&lt;name&gt;</c> in the global git config. An alias of
	/// that name that already means something else is left alone, and so is
	/// a name git would never use as an alias because it is a git command.
	/// </summary>
	/// <param name="name">The alias name.</param>
	/// <param name="output">Where to write what happened.</param>
	/// <param name="globalConfigFile">
	/// The global git config file to use instead of the user's (via
	/// <c>GIT_CONFIG_GLOBAL</c>), so tests can leave ~/.gitconfig alone; null
	/// for git's own.
	/// </param>
	/// <param name="cancellationToken">Cancels the git runs.</param>
	/// <returns>
	/// True when the alias is in place (set now or already set), false when
	/// it was not set; the reason has been written to
	/// <paramref name="output" />.
	/// </returns>
	public static async Task<bool> InstallAsync(
		string name,
		TextWriter output,
		string? globalConfigFile = null,
		CancellationToken cancellationToken = default)
	{
		Dictionary<string, string>? environment = globalConfigFile is null
			? null
			: new Dictionary<string, string>
			{
				["GIT_CONFIG_GLOBAL"] = globalConfigFile,
			};

		if (!IsValidName(name))
		{
			await output.WriteLineAsync(
				$"✗ Alias not set: '{name}' is not a valid git alias name (letters, digits and dashes).",
				cancellationToken);

			return false;
		}

		if (await IsGitCommandAsync(name, environment, cancellationToken))
		{
			await output.WriteLineAsync(
				$"✗ Alias not set: `git {name}` is a git command, and git ignores aliases that match one. Pick another name with --alias <name>.",
				cancellationToken);

			return false;
		}

		var key = $"alias.{name}";
		ProcessTextOutput current = await Git.RunAsync(
			["config", "--global", "--get", key],
			environment,
			cancellationToken);

		// Exit code 1 means unset; anything else is a real error.
		if (current.ExitStatus.ExitCode is not (0 or 1))
		{
			await output.WriteLineAsync(
				$"✗ Alias not set: could not read {key}: {current.StandardError.Trim()}",
				cancellationToken);

			return false;
		}

		if (current.ExitStatus.ExitCode == 0)
		{
			string existing = current.StandardOutput.Trim();

			if (existing == Value)
			{
				await output.WriteLineAsync(
					$"✓ Alias already set: `git {name}` commits without committy.",
					cancellationToken);

				return true;
			}

			await output.WriteLineAsync(
				$"✗ Alias not set: {key} already exists (`{existing}`) and was left alone. Pick another name with --alias <name>.",
				cancellationToken);

			return false;
		}

		ProcessTextOutput set = await Git.RunAsync(
			["config", "--global", key, Value],
			environment,
			cancellationToken);

		if (set.ExitStatus.ExitCode != 0)
		{
			await output.WriteLineAsync(
				$"✗ Alias not set: {set.StandardError.Trim()}",
				cancellationToken);

			return false;
		}

		await output.WriteLineAsync(
			$"✓ Alias set: `git {name}` commits without committy (git config --global {key}).",
			cancellationToken);

		return true;
	}

	/// <summary>
	/// Whether git has a command by this name, built in or a
	/// <c>git-&lt;name&gt;</c> on PATH. Unknown (git too old for
	/// <c>--list-cmds</c>) counts as no.
	/// </summary>
	private static async Task<bool> IsGitCommandAsync(
		string name,
		IReadOnlyDictionary<string, string>? environment,
		CancellationToken cancellationToken)
	{
		ProcessTextOutput commands = await Git.RunAsync(
			["--list-cmds=main,others"],
			environment,
			cancellationToken);

		return commands.ExitStatus.ExitCode == 0
			&& commands.StandardOutput
				.Split('\n', StringSplitOptions.TrimEntries)
				.Contains(name, StringComparer.Ordinal);
	}

	[GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9-]*$")]
	private static partial Regex ValidName();
}
