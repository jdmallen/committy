namespace JDMallen.Committy.Tests;

public class CommittyConfigResolverTests
{
	private readonly Dictionary<string, string> _environment = [];
	private readonly Dictionary<string, string> _gitConfig = [];

	private Task<CommittyConfig> Resolve(ConfigOverrides? overrides = null) =>
		Task.FromResult(
			CommittyConfigResolver.Resolve(
				overrides,
				name => _environment.GetValueOrDefault(name),
				_gitConfig.ToDictionary(
					entry => entry.Key,
					entry => new GitConfigValue(entry.Value, null))));

	[Fact]
	public async Task Settings_GitConfigBeatsEnvironment()
	{
		_gitConfig[CommittyConfigResolver.PROVIDER_KEY] = "azure";
		_environment["COMMITTY_PROVIDER"] = "anthropic";
		_gitConfig[CommittyConfigResolver.AZURE_ENDPOINT_KEY] =
			"https://config";
		_environment["AZURE_OPENAI_ENDPOINT_HOST"] = "https://env";
		_gitConfig[CommittyConfigResolver.AZURE_DEPLOYMENT_KEY] = "gpt-6-luna";
		_environment["AZURE_OPENAI_DEPLOYMENT"] = "gpt-4.1-mini";

		CommittyConfig config = await Resolve();

		Assert.Equal(Provider.Azure, config.Provider.Kind);
		Assert.Equal("https://config", config.Azure().Endpoint);
		Assert.Equal("gpt-6-luna", config.Azure().Deployment);
	}

	[Fact]
	public async Task Settings_EnvironmentIsTheFallback()
	{
		_environment["COMMITTY_PROVIDER"] = "openai";
		_environment["OPENAI_BASE_URL"] = "http://env/v1";
		_environment["OPENAI_MODEL"] = "env-model";

		CommittyConfig config = await Resolve();

		Assert.Equal(Provider.OpenAI, config.Provider.Kind);
		Assert.Equal(
			"http://env/v1",
			Assert.IsType<OpenAIConfig>(config.Provider).BaseUrl);
		Assert.Equal(
			"env-model",
			Assert.IsType<OpenAIConfig>(config.Provider).Model);
	}

	[Fact]
	public async Task Settings_FlagBeatsGitConfig()
	{
		_gitConfig[CommittyConfigResolver.PROVIDER_KEY] = "anthropic";
		_gitConfig[CommittyConfigResolver.ANTHROPIC_MODEL_KEY] = "config-model";

		CommittyConfig config =
			await Resolve(new ConfigOverrides(Model: "flag-model"));

		Assert.Equal(
			"flag-model",
			Assert.IsType<AnthropicConfig>(config.Provider).Model);
	}

	[Fact]
	public async Task Settings_BlankGitConfigFallsThrough()
	{
		_gitConfig[CommittyConfigResolver.PROVIDER_KEY] = "anthropic";
		_gitConfig[CommittyConfigResolver.ANTHROPIC_MODEL_KEY] = "  ";
		_environment["ANTHROPIC_MODEL"] = "env-model";

		CommittyConfig config = await Resolve();

		Assert.Equal(
			"env-model",
			Assert.IsType<AnthropicConfig>(config.Provider).Model);
	}

	[Theory]
	[InlineData("azure", "AZURE_OPENAI_API_KEY", "committy.azure.apikey")]
	[InlineData(
		"anthropic",
		"ANTHROPIC_API_KEY_COMMITTY",
		"committy.anthropic.apikey")]
	[InlineData("openai", "OPENAI_API_KEY_COMMITTY", "committy.openai.apikey")]
	public async Task ApiKeys_EnvironmentBeatsGitConfig(
		string provider,
		string environmentVariable,
		string gitKey)
	{
		_gitConfig[CommittyConfigResolver.PROVIDER_KEY] = provider;
		_gitConfig[gitKey] = "config-key";
		_environment[environmentVariable] = "env-key";

		CommittyConfig config = await Resolve();

		string? apiKey = config.Provider switch
		{
			AzureConfig azure         => azure.ApiKey,
			AnthropicConfig anthropic => anthropic.ApiKey,
			OpenAIConfig openAI       => openAI.ApiKey,
		};
		Assert.Equal("env-key", apiKey);
	}

	[Fact]
	public async Task ApiKeys_GitConfigIsTheFallback()
	{
		_gitConfig[CommittyConfigResolver.AZURE_API_KEY_KEY] = "config-key";

		CommittyConfig config = await Resolve();

		Assert.Equal("config-key", config.Azure().ApiKey);
	}

	[Fact]
	public async Task ApiKeys_FlagBeatsEnvironment()
	{
		_environment["AZURE_OPENAI_API_KEY"] = "env-key";

		CommittyConfig config =
			await Resolve(new ConfigOverrides(ApiKey: "flag-key"));

		Assert.Equal("flag-key", config.Azure().ApiKey);
	}

	[Theory]
	[InlineData("false", "true", false)]
	[InlineData("true", null, true)]
	[InlineData(null, "true", true)]
	[InlineData(null, null, false)]
	public async Task TitlesOnly_GitConfigBeatsEnvironment(
		string? gitValue,
		string? environmentValue,
		bool expected)
	{
		if (gitValue is not null)
		{
			_gitConfig[CommittyConfigResolver.TITLES_ONLY_KEY] = gitValue;
		}

		if (environmentValue is not null)
		{
			_environment["COMMITTY_TITLES_ONLY"] = environmentValue;
		}

		Assert.Equal(expected, (await Resolve()).TitlesOnly);
	}

	[Fact]
	public async Task Azure_ReasoningSettingsComeFromGitConfig()
	{
		_gitConfig[CommittyConfigResolver.AZURE_REASONING_MODEL_KEY] = "y";
		_gitConfig[CommittyConfigResolver.AZURE_MAX_TOKENS_KEY] = "4096";

		CommittyConfig config = await Resolve();

		Assert.True(config.Azure().ReasoningModel);
		Assert.Equal(4096, config.MaxTokensOverride);
	}

	[Fact]
	public async Task AzureTimeout_DefaultsToAzureDefault()
	{
		CommittyConfig config = await Resolve();

		Assert.Equal(
			CommittyConfigResolver.DEFAULT_AZURE_TIMEOUT_SECONDS,
			config.TimeoutSeconds);
		Assert.Equal(
			CommittyConfigResolver.AZURE_TIMEOUT_KEY,
			config.TimeoutSettingKey);
	}

	[Theory]
	[InlineData("240", 240)]
	[InlineData("0", CommittyConfigResolver.DEFAULT_AZURE_TIMEOUT_SECONDS)]
	[InlineData("soon", CommittyConfigResolver.DEFAULT_AZURE_TIMEOUT_SECONDS)]
	public async Task AzureTimeout_ComesFromGitConfig(
		string value,
		int expected)
	{
		_gitConfig[CommittyConfigResolver.AZURE_TIMEOUT_KEY] = value;

		CommittyConfig config = await Resolve();

		Assert.Equal(expected, config.TimeoutSeconds);
	}

	[Fact]
	public async Task Provider_Unknown_IsKeptForValidation()
	{
		_gitConfig[CommittyConfigResolver.PROVIDER_KEY] = "antropic";

		CommittyConfig config = await Resolve();

		Assert.Equal("antropic", config.UnknownProvider);
		string? problem = config.Validate();
		Assert.NotNull(problem);
		Assert.StartsWith("Unknown provider 'antropic'", problem);
	}

	[Fact]
	public async Task Provider_UnknownFlag_BeatsValidGitConfig()
	{
		_gitConfig[CommittyConfigResolver.PROVIDER_KEY] = "anthropic";

		CommittyConfig config = await Resolve(
			new ConfigOverrides("gemini"));

		Assert.Equal("gemini", config.UnknownProvider);
		Assert.Contains("gemini", config.Validate());
	}

	[Fact]
	public async Task Provider_Unset_IsAzureWithNoUnknown()
	{
		CommittyConfig config = await Resolve();

		Assert.Equal(Provider.Azure, config.Provider.Kind);
		Assert.Null(config.UnknownProvider);
	}

	[Fact]
	public async Task AzureAuth_DefaultsToApiKey()
	{
		CommittyConfig config = await Resolve();

		Assert.Equal(AzureAuth.ApiKey, config.Azure().Auth);
		Assert.Null(config.Azure().UnknownAuth);
		Assert.Null(config.Azure().TenantId);
	}

	[Fact]
	public async Task AzureAuth_GitConfig_ReadsAllAzureCliSettings()
	{
		_gitConfig[CommittyConfigResolver.AZURE_AUTH_KEY] = "AzureCli";
		_gitConfig[CommittyConfigResolver.AZURE_TENANT_KEY] = "contoso.com";
		_gitConfig[CommittyConfigResolver.AZURE_SCOPE_KEY] =
			AzureOpenAIScopes.COGNITIVE_SERVICES;
		_gitConfig[CommittyConfigResolver.AZURE_AZ_PATH_KEY] = "/opt/az/bin/az";

		AzureConfig azure = (await Resolve()).Azure();

		Assert.Equal(AzureAuth.AzureCli, azure.Auth);
		Assert.Equal("contoso.com", azure.TenantId);
		Assert.Equal(AzureOpenAIScopes.COGNITIVE_SERVICES, azure.Scope);
		Assert.Equal("/opt/az/bin/az", azure.AzPath);
	}

	[Fact]
	public async Task AzureAuth_FlagsBeatGitConfig()
	{
		_gitConfig[CommittyConfigResolver.AZURE_AUTH_KEY] = "apikey";
		_gitConfig[CommittyConfigResolver.AZURE_TENANT_KEY] = "config.com";

		AzureConfig azure = (await Resolve(
				new ConfigOverrides(
					AzureAuth: "azurecli",
					TenantId: "flag.com")))
			.Azure();

		Assert.Equal(AzureAuth.AzureCli, azure.Auth);
		Assert.Equal("flag.com", azure.TenantId);
	}

	[Fact]
	public async Task AzureAuth_Unknown_IsKeptForValidation()
	{
		_gitConfig[CommittyConfigResolver.AZURE_AUTH_KEY] = "kerberos";

		AzureConfig azure = (await Resolve()).Azure();

		Assert.Equal("kerberos", azure.UnknownAuth);
		Assert.Contains("kerberos", azure.Validate());
	}

	[Fact]
	public async Task AzureAuth_IsNotReadFromTheEnvironment()
	{
		// Only flags and git config select keyless auth; a stray export must
		// not switch a working key setup over.
		_environment["COMMITTY_AZURE_AUTH"] = "azurecli";

		Assert.Equal(AzureAuth.ApiKey, (await Resolve()).Azure().Auth);
	}

	[Fact]
	public Task AzureAuth_Sources_AreRecorded()
	{
		try
		{
			var gitConfig = new Dictionary<string, GitConfigValue>
			{
				[CommittyConfigResolver.AZURE_AUTH_KEY] =
					new("azurecli", "global"),
			};

			ResolvedConfig resolved =
				CommittyConfigResolver.ResolveWithSources(
					new ConfigOverrides(TenantId: "flag.com"),
					_ => null,
					gitConfig);

			Assert.Equal(
				"git config --global",
				resolved.Sources[CommittyConfigResolver.AZURE_AUTH_KEY]
					.ToString());
			Assert.Equal(
				ConfigSource.FromFlag,
				resolved.Sources[CommittyConfigResolver.AZURE_TENANT_KEY]);
			Assert.Equal(
				ConfigSource.FromDefault,
				resolved.Sources[CommittyConfigResolver.AZURE_SCOPE_KEY]);

			return Task.CompletedTask;
		}
		catch (Exception exception)
		{
			return Task.FromException(exception);
		}
	}

	[Theory]
	[InlineData(
		"\"c1d94805-5918-40a2-a8d8-9d8452889856\"",
		"c1d94805-5918-40a2-a8d8-9d8452889856")]
	[InlineData(" 'contoso.com' ", "contoso.com")]
	[InlineData("\" spaced \"", "spaced")]
	[InlineData("\"mismatched'", "\"mismatched'")]
	[InlineData("\"", "\"")]
	[InlineData("it's", "it's")]
	[InlineData("  plain  ", "plain")]
	public void Unquote_StripsOneMatchingPair(string line, string expected) =>
		Assert.Equal(expected, CommittyConfigResolver.Unquote(line));

	[Theory]
	[InlineData("true", true)]
	[InlineData("yes", true)]
	[InlineData("1", true)]
	[InlineData("false", false)]
	[InlineData("", false)]
	public async Task Skip_FromGitConfig_IsTruthyOnly(string value, bool skip)
	{
		_gitConfig[CommittyConfigResolver.SKIP_KEY] = value;

		CommittyConfig config = await Resolve();

		Assert.Equal(skip, config.SkipScope is not null);
	}

	[Fact]
	public void Skip_KeepsTheScope()
	{
		CommittyConfig config = CommittyConfigResolver.Resolve(
			null,
			_ => null,
			new Dictionary<string, GitConfigValue>
			{
				[CommittyConfigResolver.SKIP_KEY] =
					new("true", "command"),
			});

		Assert.Equal("command", config.SkipScope);
	}

	[Fact]
	public async Task Skip_Unset_IsNull()
	{
		CommittyConfig config = await Resolve();

		Assert.Null(config.SkipScope);
	}
}
