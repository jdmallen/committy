using System.Diagnostics;

namespace JDMallen.Committy;

/// <summary>
/// The one-shot skip <c>committy skip</c> arms: a file in the git directory
/// that the hook deletes the next time it would generate. Found through
/// <c>git rev-parse --git-path</c>, so each worktree has its own.
/// </summary>
public static class SkipSentinel
{
	/// <summary>
	/// The file's name, in the style of git's own <c>MERGE_HEAD</c> and
	/// <c>COMMIT_EDITMSG</c>.
	/// </summary>
	public const string FILE_NAME = "COMMITTY_SKIP_NEXT";

	/// <summary>
	/// The sentinel's absolute path for the repository git sees from the
	/// current directory.
	/// </summary>
	/// <exception cref="InvalidOperationException">
	/// Not inside a git repository.
	/// </exception>
	public static async Task<string> GetPathAsync(
		CancellationToken cancellationToken = default)
	{
		ProcessTextOutput result = await Git.RunAsync(
			["rev-parse", "--git-path", FILE_NAME],
			cancellationToken);
		string path = result.StandardOutput.Trim();

		if (result.ExitStatus.ExitCode != 0 || path.Length == 0)
		{
			throw new InvalidOperationException(
				"Not inside a git repository.");
		}

		// git prints it relative to the current directory.
		return Path.GetFullPath(path);
	}

	/// <summary>
	/// Arms the skip. The file holds the time it was armed, only so a
	/// curious look at it makes sense.
	/// </summary>
	/// <returns>The sentinel's path.</returns>
	public static async Task<string> ArmAsync(
		CancellationToken cancellationToken = default)
	{
		string path = await GetPathAsync(cancellationToken);
		await File.WriteAllTextAsync(
			path,
			DateTimeOffset.Now.ToString("O") + "\n",
			cancellationToken);

		return path;
	}

	public static async Task<bool> IsArmedAsync(
		CancellationToken cancellationToken = default) =>
		File.Exists(await GetPathAsync(cancellationToken));

	/// <summary>Removes the skip, if armed.</summary>
	/// <returns>Whether it was armed.</returns>
	public static async Task<bool> DisarmAsync(
		CancellationToken cancellationToken = default) =>
		TryDelete(await GetPathAsync(cancellationToken));

	/// <summary>
	/// Uses up the skip: deletes the sentinel and says whether it was there.
	/// Never throws: outside a repository, or on any error, the answer is
	/// "not armed", so the hook goes on generating.
	/// </summary>
	public static async Task<bool> TryConsumeAsync(
		CancellationToken cancellationToken = default)
	{
		try
		{
			return TryDelete(await GetPathAsync(cancellationToken));
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			return false;
		}
	}

	/// <summary>
	/// Deletes the file, if there. <see cref="File.Delete" /> does nothing for
	/// a file another process deleted first.
	/// </summary>
	private static bool TryDelete(string path)
	{
		if (!File.Exists(path))
		{
			return false;
		}

		File.Delete(path);

		return true;
	}
}
