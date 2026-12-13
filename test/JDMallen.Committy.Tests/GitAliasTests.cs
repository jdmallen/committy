using System.Diagnostics;

namespace JDMallen.Committy.Tests;

/// <summary>
/// The <c>install-hook --alias</c> step, against a temp global config file
/// so ~/.gitconfig is never touched.
/// </summary>
public sealed class GitAliasTests : IDisposable
{
	private readonly string _root = Directory
		.CreateTempSubdirectory("committy-alias-")
		.FullName;

	private string ConfigFile => Path.Combine(_root, "gitconfig");

	public void Dispose() => Directory.Delete(_root, true);

	private async Task<string?> GetAliasAsync(string name)
	{
		ProcessTextOutput result = await RunConfigAsync(
			"--get",
			$"alias.{name}");

		return result.ExitStatus.ExitCode == 0
			? result.StandardOutput.Trim()
			: null;
	}

	private Task<ProcessTextOutput> RunConfigAsync(params string[] arguments) =>
		Git.RunAsync(
			["config", "--file", ConfigFile, .. arguments],
			null,
			TestContext.Current.CancellationToken);

	[Fact]
	public async Task Install_NewName_SetsAliasToSkipThenCommit()
	{
		var output = new StringWriter();

		bool ok = await GitAlias.InstallAsync(
			"cq",
			output,
			ConfigFile,
			TestContext.Current.CancellationToken);

		Assert.True(ok);
		Assert.Equal(
			"-c committy.skip=true commit",
			await GetAliasAsync("cq"));
		Assert.Contains("✓ Alias set: `git cq`", output.ToString());
	}

	[Fact]
	public async Task Install_Again_SaysAlreadySet()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		await GitAlias.InstallAsync(
			"cq",
			new StringWriter(),
			ConfigFile,
			token);
		var output = new StringWriter();

		bool ok = await GitAlias.InstallAsync(
			"cq",
			output,
			ConfigFile,
			token);

		Assert.True(ok);
		Assert.Contains("✓ Alias already set", output.ToString());
	}

	[Fact]
	public async Task Install_NameTaken_LeavesItAndFails()
	{
		await RunConfigAsync("alias.cq", "commit --quiet");
		var output = new StringWriter();

		bool ok = await GitAlias.InstallAsync(
			"cq",
			output,
			ConfigFile,
			TestContext.Current.CancellationToken);

		Assert.False(ok);
		Assert.Equal("commit --quiet", await GetAliasAsync("cq"));
		Assert.Contains("already exists", output.ToString());
	}

	[Theory]
	[InlineData("commit", "is a git command")]
	[InlineData("../repo", "not a valid git alias name")]
	public async Task Install_UnusableName_Fails(string name, string reason)
	{
		var output = new StringWriter();

		bool ok = await GitAlias.InstallAsync(
			name,
			output,
			ConfigFile,
			TestContext.Current.CancellationToken);

		Assert.False(ok);
		Assert.Contains(reason, output.ToString());
		Assert.False(File.Exists(ConfigFile));
	}

	/// <summary>
	/// The promise behind the alias: a <c>-c</c> setting lasts only for that
	/// git run, so the skip never sticks to later commits.
	/// </summary>
	[Fact]
	public async Task GitDashC_OnCommit_DoesNotPersistTheSkip()
	{
		string repo = Path.Combine(_root, "repo");
		await TestGit.RunAsync(
			"init",
			"--quiet",
			"--template=",
			repo);
		await TestGit.RunAsync(
			"-C",
			repo,
			"-c",
			"user.name=t",
			"-c",
			"user.email=t@t",
			"-c",
			"committy.skip=true",
			"commit",
			"--quiet",
			"--allow-empty",
			"-m",
			"skipped");

		ProcessTextOutput result = await Git.RunAsync(
			["-C", repo, "config", "--get", CommittyConfigResolver.SKIP_KEY],
			null,
			TestContext.Current.CancellationToken);

		Assert.Equal(1, result.ExitStatus.ExitCode);
	}
}
