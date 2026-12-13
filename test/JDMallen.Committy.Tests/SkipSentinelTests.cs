namespace JDMallen.Committy.Tests;

/// <summary>
/// <c>committy skip</c> and its sentinel, against real temp repositories.
/// Changes the working directory, so it shares the non-parallel collection.
/// </summary>
[Collection("git-cwd")]
public class SkipSentinelTests
{
	private static async Task InDirectoryAsync(
		Func<string, Task> body,
		bool gitInit = true)
	{
		string original = Directory.GetCurrentDirectory();
		string root = Directory.CreateTempSubdirectory("committy-skip-")
			.FullName;
		string dir = Path.Combine(root, "repo");
		Directory.CreateDirectory(dir);

		try
		{
			if (gitInit)
			{
				await TestGit.RunAsync(
					"-C",
					dir,
					"init",
					"--quiet",
					"--template=");
			}

			Directory.SetCurrentDirectory(dir);
			await body(dir);
		}
		finally
		{
			Directory.SetCurrentDirectory(original);

			try
			{
				Directory.Delete(root, true);
			}
			catch (Exception)
			{
				// Best effort cleanup.
			}
		}
	}

	[Fact]
	public async Task Arm_ThenConsume_UsesItUpOnce() =>
		await InDirectoryAsync(async repo =>
		{
			CancellationToken token = TestContext.Current.CancellationToken;
			string path = await SkipSentinel.ArmAsync(token);

			Assert.Equal(
				Path.Combine(repo, ".git", SkipSentinel.FILE_NAME),
				path);
			Assert.True(await SkipSentinel.IsArmedAsync(token));
			Assert.True(await SkipSentinel.TryConsumeAsync(token));
			Assert.False(await SkipSentinel.IsArmedAsync(token));
			Assert.False(await SkipSentinel.TryConsumeAsync(token));
		});

	[Fact]
	public async Task GetPath_FromSubdirectory_IsAbsolute() =>
		await InDirectoryAsync(async repo =>
		{
			Directory.CreateDirectory(Path.Combine(repo, "sub"));
			Directory.SetCurrentDirectory(Path.Combine(repo, "sub"));

			Assert.Equal(
				Path.Combine(repo, ".git", SkipSentinel.FILE_NAME),
				await SkipSentinel.GetPathAsync(
					TestContext.Current.CancellationToken));
		});

	[Fact]
	public async Task Worktree_HasItsOwnSentinel() =>
		await InDirectoryAsync(async repo =>
		{
			CancellationToken token = TestContext.Current.CancellationToken;
			await TestGit.RunAsync(
				"-C",
				repo,
				"-c",
				"user.name=t",
				"-c",
				"user.email=t@t",
				"commit",
				"--quiet",
				"--allow-empty",
				"-m",
				"init");
			string worktree = Path.Combine(
				Path.GetDirectoryName(repo)!,
				"wt");
			await TestGit.RunAsync(
				"-C",
				repo,
				"worktree",
				"add",
				"--quiet",
				worktree);

			await SkipSentinel.ArmAsync(token);
			Directory.SetCurrentDirectory(worktree);

			Assert.False(await SkipSentinel.IsArmedAsync(token));
			Assert.NotEqual(
				Path.Combine(repo, ".git", SkipSentinel.FILE_NAME),
				await SkipSentinel.GetPathAsync(token));
		});

	[Fact]
	public async Task OutsideRepo_ArmThrowsAndConsumeSaysNotArmed() =>
		await InDirectoryAsync(
			async _ =>
			{
				CancellationToken token =
					TestContext.Current.CancellationToken;

				await Assert.ThrowsAsync<InvalidOperationException>(() =>
					SkipSentinel.ArmAsync(token));
				Assert.False(await SkipSentinel.TryConsumeAsync(token));
			},
			false);

	[Fact]
	public async Task SkipCommand_ArmStatusCancel_ReportsEachStep() =>
		await InDirectoryAsync(async _ =>
		{
			CancellationToken token = TestContext.Current.CancellationToken;
			var output = new StringWriter();

			await SkipCommand.RunAsync(
				false,
				false,
				output,
				token);
			await SkipCommand.RunAsync(
				false,
				true,
				output,
				token);
			await SkipCommand.RunAsync(
				true,
				false,
				output,
				token);
			await SkipCommand.RunAsync(
				true,
				false,
				output,
				token);
			await SkipCommand.RunAsync(
				false,
				true,
				output,
				token);

			string[] lines = output.ToString()
				.Split('\n', StringSplitOptions.RemoveEmptyEntries);
			Assert.Equal(5, lines.Length);
			Assert.Contains("will skip the next commit here", lines[0]);
			Assert.StartsWith("A skip is armed", lines[1]);
			Assert.StartsWith("Skip cancelled", lines[2]);
			Assert.StartsWith("No skip was armed", lines[3]);
			Assert.StartsWith("No skip is armed", lines[4]);
		});
}
