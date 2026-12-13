namespace JDMallen.Committy.Tests;

/// <summary>
/// The hook runs on every <c>git commit</c>: it must never throw, never
/// write a non-comment line it did not get from the model, and leave the
/// file alone when there is nothing to do.
/// </summary>
public sealed class PrepareCommitMsgCommandTests : IDisposable
{
	private const string GIT_TEMPLATE =
		"\n# Please enter the commit message for your changes.\n";

	private readonly string _commitMsgFile = Path.GetTempFileName();

	public PrepareCommitMsgCommandTests()
	{
		File.WriteAllText(_commitMsgFile, GIT_TEMPLATE);
	}

	public void Dispose() => File.Delete(_commitMsgFile);

	private static CommittyConfig ReadyConfig() =>
		new()
		{
			Provider = new OpenAIConfig
			{
				BaseUrl = "http://127.0.0.1:9/v1",
				Model = "test-model",
				TimeoutSeconds = 30,
				MaxTokens = 2048,
			},
		};

	private static HookSteps Steps(
		string? patch = "diff --git a/f b/f\n+x",
		CommittyConfig? config = null,
		Func<CommitSuggestions>? generate = null,
		List<TokenUsage?>? recorded = null,
		FakeSentinel? sentinel = null,
		Func<CancellationToken, Task<CommitSuggestions>>? generateAsync =
			null,
		FakeListener? listener = null) =>
		new(
			_ => Task.FromResult(patch),
			_ => Task.FromResult(config ?? ReadyConfig()),
			(_, _, cancellationToken) => generateAsync is not null
				? generateAsync(cancellationToken)
				: Task.FromResult(
					generate?.Invoke()
					?? throw new InvalidOperationException(
						"generate not set")),
			usage => recorded?.Add(usage),
			_ => Task.FromResult(sentinel?.Consume() ?? false),
			_ => Task.FromResult<ISkipKeyListener>(
				listener ?? new FakeListener()));

	/// <summary>An armed or unarmed <c>committy skip</c>.</summary>
	private sealed class FakeSentinel(bool armed)
	{
		public bool Armed { get; private set; } = armed;

		public bool Consume()
		{
			bool was = Armed;
			Armed = false;

			return was;
		}
	}

	/// <summary>A terminal whose skip key is pressed, or never.</summary>
	private sealed class FakeListener(bool pressed = false) : ISkipKeyListener
	{
		public Task Pressed { get; } = pressed
			? Task.CompletedTask
			: new TaskCompletionSource().Task;

		public bool Disposed { get; private set; }

		public ValueTask DisposeAsync()
		{
			Disposed = true;

			return ValueTask.CompletedTask;
		}
	}

	private static CommittyConfig SkipConfig(string scope) =>
		new()
		{
			Provider = ReadyConfig().Provider,
			SkipScope = scope,
		};

	private string AppendedText() =>
		File.ReadAllText(_commitMsgFile)[GIT_TEMPLATE.Length..];

	private void AssertOnlyCommentsAppended()
	{
		string text = File.ReadAllText(_commitMsgFile);
		Assert.StartsWith(GIT_TEMPLATE, text);
		string[] appended = AppendedText()
			.Split('\n', StringSplitOptions.RemoveEmptyEntries);
		Assert.NotEmpty(appended);
		Assert.All(appended, line => Assert.StartsWith("#", line));
	}

	[Fact]
	public async Task RunAsync_NothingStaged_LeavesFileUntouched()
	{
		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(null),
			TestContext.Current.CancellationToken);

		Assert.Equal(
			GIT_TEMPLATE,
			await File.ReadAllTextAsync(
				_commitMsgFile,
				TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task RunAsync_ConfigProblem_AppendsCommentsOnly()
	{
		var incomplete = new CommittyConfig
		{
			Provider = new OpenAIConfig
			{
				BaseUrl = null,
				Model = "test-model",
				TimeoutSeconds = 30,
				MaxTokens = 2048,
			},
		};

		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(config: incomplete),
			TestContext.Current.CancellationToken);

		AssertOnlyCommentsAppended();
		Assert.Contains("OpenAI base URL is required", AppendedText());
		Assert.Contains("committy config", AppendedText());
	}

	[Fact]
	public async Task RunAsync_EmptyModelResponse_AppendsNoMessageComment()
	{
		var recorded = new List<TokenUsage?>();
		var usage = new TokenUsage(100, 0);

		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(
				generate: () => new CommitSuggestions([], usage),
				recorded: recorded),
			TestContext.Current.CancellationToken);

		AssertOnlyCommentsAppended();
		Assert.Contains("The model returned no message", AppendedText());
		Assert.Equal([usage], recorded);
	}

	[Fact]
	public async Task RunAsync_GenerateThrows_CommentsEveryLineAndNeverThrows()
	{
		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(
				generate: () => throw new InvalidOperationException(
					"provider request failed: boom\nsecond line from az")),
			TestContext.Current.CancellationToken);

		AssertOnlyCommentsAppended();
		Assert.Contains("provider request failed: boom", AppendedText());
		Assert.Contains("second line from az", AppendedText());
	}

	[Fact]
	public async Task RunAsync_Suggestion_WritesMessageAboveTemplate()
	{
		var recorded = new List<TokenUsage?>();
		var usage = new TokenUsage(1200, 34);

		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(
				generate: () => new CommitSuggestions(
					["feat: add thing\n\nWhy it matters."],
					usage),
				recorded: recorded),
			TestContext.Current.CancellationToken);

		string text = await File.ReadAllTextAsync(
			_commitMsgFile,
			TestContext.Current.CancellationToken);
		Assert.StartsWith("feat: add thing\n\nWhy it matters.", text);
		Assert.Contains("# Please enter the commit message", text);
		Assert.Equal([usage], recorded);
	}

	[Fact]
	public async Task RunAsync_SkipFromGitDashC_SkipsBeforeAnythingElse()
	{
		var sentinel = new FakeSentinel(true);

		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(config: SkipConfig("command"), sentinel: sentinel),
			TestContext.Current.CancellationToken);

		AssertOnlyCommentsAppended();
		Assert.Equal(
			"# Committy: skipped (git -c committy.skip).\n",
			AppendedText());
		Assert.True(sentinel.Armed);
	}

	[Fact]
	public async Task RunAsync_PersistentSkip_SaysHowToUnsetIt()
	{
		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(config: SkipConfig("global")),
			TestContext.Current.CancellationToken);

		AssertOnlyCommentsAppended();
		Assert.Contains("set in global config", AppendedText());
		Assert.Contains(
			"git config --global --unset committy.skip",
			AppendedText());
	}

	[Fact]
	public async Task RunAsync_SkipArmed_ConsumesItAndSkips()
	{
		var sentinel = new FakeSentinel(true);

		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(sentinel: sentinel),
			TestContext.Current.CancellationToken);

		Assert.Equal(
			"# Committy: skipped (committy skip).\n",
			AppendedText());
		Assert.False(sentinel.Armed);
	}

	[Fact]
	public async Task RunAsync_SkipArmedNothingStaged_KeepsItArmed()
	{
		var sentinel = new FakeSentinel(true);

		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(null, sentinel: sentinel),
			TestContext.Current.CancellationToken);

		Assert.Equal(
			GIT_TEMPLATE,
			await File.ReadAllTextAsync(
				_commitMsgFile,
				TestContext.Current.CancellationToken));
		Assert.True(sentinel.Armed);
	}

	[Fact]
	public async Task RunAsync_KeyPressedWhileGenerating_SkipsAtOnce()
	{
		var listener = new FakeListener(true);
		var recorded = new List<TokenUsage?>();
		CancellationToken generationToken = CancellationToken.None;

		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(

				// Never finishes on its own: the skip must not wait for it.
				generateAsync: cancellationToken =>
				{
					generationToken = cancellationToken;

					return new TaskCompletionSource<CommitSuggestions>()
						.Task;
				},
				recorded: recorded,
				listener: listener),
			TestContext.Current.CancellationToken);

		Assert.Equal(
			"# Committy: skipped (key pressed).\n",
			AppendedText());
		Assert.True(generationToken.IsCancellationRequested);
		Assert.True(listener.Disposed);
		Assert.Empty(recorded);
	}

	[Fact]
	public async Task RunAsync_GenerationDoneAndKeyPressed_ResultWins()
	{
		var listener = new FakeListener(true);

		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(
				generate: () => new CommitSuggestions(
					["feat: add thing"],
					null),
				listener: listener),
			TestContext.Current.CancellationToken);

		Assert.StartsWith(
			"feat: add thing",
			await File.ReadAllTextAsync(
				_commitMsgFile,
				TestContext.Current.CancellationToken));
		Assert.True(listener.Disposed);
	}

	[Fact]
	public async Task RunAsync_TimeoutWithoutKeyPress_ReportsTheError()
	{
		var listener = new FakeListener();

		await PrepareCommitMsgCommand.RunAsync(
			_commitMsgFile,
			Steps(
				generateAsync: _ => Task.FromException<CommitSuggestions>(
					new TaskCanceledException("The request timed out.")),
				listener: listener),
			TestContext.Current.CancellationToken);

		AssertOnlyCommentsAppended();
		Assert.Contains("The request timed out.", AppendedText());
		Assert.DoesNotContain("skipped", AppendedText());
		Assert.True(listener.Disposed);
	}
}
