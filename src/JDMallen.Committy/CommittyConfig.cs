using JDMallen.Toolbox.AI.Azure;

namespace JDMallen.Committy;

public enum Provider
{
	Azure,
	Anthropic,
	OpenAI,
}

/// <summary>How committy authenticates to Azure OpenAI.</summary>
public enum AzureAuth
{
	/// <summary>An <c>api-key</c> header (the default).</summary>
	ApiKey,

	/// <summary>
	/// A Microsoft Entra ID bearer token from the signed-in Azure CLI
	/// (<c>az account get-access-token</c>).
	/// </summary>
	AzureCli,

	/// <summary>
	/// A Microsoft Entra ID bearer token from Azure.Identity: a browser or
	/// device code sign-in remembered in an encrypted cache, or another
	/// credential named by <see cref="AzureConfig.Credential" />.
	/// </summary>
	AzureIdentity,
}

/// <summary>
/// One provider's settings. Closed: the three providers below are the only
/// kinds, so a <c>switch</c> over them needs no default arm, and adding a
/// provider makes every switch that misses it a compile error.
/// </summary>
public closed class ProviderConfig
{
	/// <summary>Which provider these settings are for.</summary>
	public abstract Provider Kind { get; }

	/// <summary>
	/// The generation budget to use, or null to keep the prompt's own per-mode
	/// default. The OpenAI provider and Azure reasoning deployments override
	/// it, because a thinking block is spent from the same budget as the
	/// answer.
	/// </summary>
	public virtual int? MaxTokensOverride => null;

	/// <summary>
	/// The HTTP timeout. Anthropic answers in seconds; Azure and the
	/// self-hosted path override it.
	/// </summary>

	// ReSharper disable once AutoPropertyCanBeMadeGetOnly.Global
	public virtual int TimeoutSeconds { get; init; } =
		CommittyConfig.DEFAULT_TIMEOUT_SECONDS;

	/// <summary>
	/// The git config key that sets <see cref="TimeoutSeconds" />, named in
	/// the timeout error; null when the provider has no such setting.
	/// </summary>
	public virtual string? TimeoutSettingKey => null;

	/// <summary>
	/// Returns a human-readable error if these settings are incomplete or
	/// invalid, else null.
	/// </summary>
	public abstract string? Validate();
}

/// <summary>
/// Azure OpenAI settings. <see cref="Endpoint" /> is required, and so is
/// <see cref="ApiKey" /> when <see cref="Auth" /> is
/// <see cref="AzureAuth.ApiKey" />.
/// </summary>
public sealed class AzureConfig : ProviderConfig
{
	public override Provider Kind => Provider.Azure;

	public string? ApiKey { get; init; }

	public AzureAuth Auth { get; init; } = AzureAuth.ApiKey;

	/// <summary>
	/// The configured <c>committy.azure.auth</c> value when it names no known
	/// method, so <see cref="Validate" /> can report it; otherwise null.
	/// </summary>
	public string? UnknownAuth { get; init; }

	/// <summary>
	/// The Azure.Identity credential for <see cref="AzureAuth.AzureIdentity" />.
	/// </summary>
	public AzureCredentialKind Credential { get; init; } =
		AzureCredentialKind.InteractiveBrowser;

	/// <summary>
	/// The configured <c>committy.azure.credential</c> value when it names no
	/// known credential, so <see cref="Validate" /> can report it; otherwise
	/// null.
	/// </summary>
	public string? UnknownCredential { get; init; }

	/// <summary>
	/// Where the browser or device code sign-in is remembered (account and
	/// tenant ids; the tokens stay in the system keyring).
	/// </summary>
	public string AuthenticationRecordPath { get; init; } =
		DefaultAuthenticationRecordPath();

	/// <summary>
	/// <c>auth-record.json</c> in committy's per-user config directory
	/// (<c>~/.config/committy</c> on Linux and macOS, <c>%APPDATA%\committy</c>
	/// on Windows).
	/// </summary>
	private static string DefaultAuthenticationRecordPath() =>
		Path.Combine(
			Environment.GetFolderPath(
				Environment.SpecialFolder.ApplicationData),
			"committy",
			"auth-record.json");

	/// <summary>
	/// The Entra tenant (GUID or domain) to get tokens from, or null for the
	/// tenant of the current <c>az</c> account (azurecli) or the credential's
	/// own default (azureidentity).
	/// </summary>
	public string? TenantId { get; init; }

	/// <summary>
	/// The token scope, or null for <see cref="AzureOpenAIScopes.DEFAULT" />.
	/// </summary>
	public string? Scope { get; init; }

	/// <summary>
	/// The full path to <c>az</c>, for when the PATH committy runs with lacks it
	/// (e.g. a git hook launched from a GUI client), or null to use PATH.
	/// </summary>
	public string? AzPath { get; init; }

	public required string Deployment { get; init; }

	public string? Endpoint { get; init; }

	/// <summary>
	/// Generation budget, or null to keep the prompt's own per-mode default
	/// (or <see cref="CommittyConfigResolver.DEFAULT_AZURE_REASONING_MAX_TOKENS" />
	/// for a reasoning deployment).
	/// </summary>
	public int? MaxTokens { get; init; }

	/// <summary>
	/// Set for a reasoning deployment (o-series, gpt-5 and later reasoning
	/// models): <c>temperature</c> is then not sent, because those models reject
	/// sampling parameters, and the budget defaults higher because the hidden
	/// reasoning is spent from it.
	/// </summary>
	public bool ReasoningModel { get; init; }

	/// <summary>
	/// HTTP timeout. Higher than the other hosted provider's because an idle
	/// deployment can hold the first request for minutes before inference.
	/// </summary>
	public override int TimeoutSeconds { get; init; } =
		CommittyConfigResolver.DEFAULT_AZURE_TIMEOUT_SECONDS;

	public override string TimeoutSettingKey =>
		CommittyConfigResolver.AZURE_TIMEOUT_KEY;

	/// <summary>
	/// The configured budget; otherwise a higher default for a reasoning
	/// deployment, or null for the prompt's own.
	/// </summary>
	public override int? MaxTokensOverride =>
		MaxTokens
		?? (ReasoningModel
			? CommittyConfigResolver.DEFAULT_AZURE_REASONING_MAX_TOKENS
			: null);

	/// <summary>The Azure CLI token provider settings for this config.</summary>
	public AzureCliTokenProviderOptions TokenProviderOptions() =>
		new()
		{
			Scope = EffectiveScope,
			TenantId = string.IsNullOrWhiteSpace(TenantId)
				? null
				: TenantId.Trim(),
			AzExecutablePath = string.IsNullOrWhiteSpace(AzPath)
				? null
				: AzPath.Trim(),
		};

	/// <summary>The token scope to request.</summary>
	public string EffectiveScope =>
		string.IsNullOrWhiteSpace(Scope)
			? AzureOpenAIScopes.DEFAULT
			: Scope.Trim();

	/// <summary>
	/// The Azure.Identity settings for this config. Pass
	/// <paramref name="allowInteractiveAuthentication" /> false where a sign-in
	/// prompt would be wrong, such as inside a git hook.
	/// </summary>
	public AzureCredentialOptions CredentialOptions(
		bool allowInteractiveAuthentication) =>
		new()
		{
			Kind = Credential,
			TenantId = string.IsNullOrWhiteSpace(TenantId)
				? null
				: TenantId.Trim(),
			CacheName = "committy",
			AuthenticationRecordPath = AuthenticationRecordPath,
			AllowInteractiveAuthentication = allowInteractiveAuthentication,
		};

	/// <summary>
	/// Whether this config signs in through a browser or device code, and so
	/// needs <c>committy config</c> to sign in before a hook can run.
	/// </summary>
	public bool UsesInteractiveSignIn =>
		Auth == AzureAuth.AzureIdentity
		&& AzureCredentialFactory.IsInteractive(Credential);

	public override string? Validate()
	{
		if (UnknownAuth is not null)
		{
			return
				$"Unknown Azure auth '{UnknownAuth}' in {CommittyConfigResolver.AZURE_AUTH_KEY} (expected apikey, azurecli or azureidentity).";
		}

		if (Auth == AzureAuth.AzureIdentity && UnknownCredential is not null)
		{
			return
				$"Unknown Azure credential '{UnknownCredential}' in {CommittyConfigResolver.AZURE_CREDENTIAL_KEY} (expected {CommittyConfigResolver.AZURE_CREDENTIAL_NAMES}).";
		}

		if (string.IsNullOrWhiteSpace(Endpoint))
		{
			return
				"Azure OpenAI endpoint is required (run `committy config` or set AZURE_OPENAI_ENDPOINT_HOST).";
		}

		return Auth switch
		{
			AzureAuth.AzureCli or AzureAuth.AzureIdentity =>
				ValidateTokenProviderOptions(),
			_ => string.IsNullOrWhiteSpace(ApiKey)
				? "Azure OpenAI API key is required (run `committy config` or set AZURE_OPENAI_API_KEY)."
				: null,
		};
	}

	/// <summary>
	/// Builds the Azure CLI token provider the same way a request would, so a
	/// bad tenant or scope is reported up front, naming the setting to fix.
	/// Azure.Identity takes the same tenant and scope forms, so its config is
	/// checked the same way.
	/// </summary>
	private string? ValidateTokenProviderOptions()
	{
		AzureCliTokenProviderOptions options = TokenProviderOptions();

		return options.FindInvalidProperty() switch
		{
			nameof(AzureCliTokenProviderOptions.TenantId) =>
				$"{CommittyConfigResolver.AZURE_TENANT_KEY} must be a tenant GUID or domain name (got '{options.TenantId}').",
			nameof(AzureCliTokenProviderOptions.Scope) =>
				$"{CommittyConfigResolver.AZURE_SCOPE_KEY} must be an https URL such as {AzureOpenAIScopes.DEFAULT} (got '{options.Scope}').",
			{ } property => $"Invalid Azure CLI setting: {property}.",
			null         => null,
		};
	}
}

/// <summary>Anthropic (Claude) settings. <see cref="ApiKey" /> is required.</summary>
public sealed class AnthropicConfig : ProviderConfig
{
	public override Provider Kind => Provider.Anthropic;

	public string? ApiKey { get; init; }

	public required string Model { get; init; }

	public override string? Validate() =>
		string.IsNullOrWhiteSpace(ApiKey)
			? "Anthropic API key is required (run `committy config` or set ANTHROPIC_API_KEY_COMMITTY)."
			: null;
}

/// <summary>
/// Settings for any endpoint speaking the OpenAI <c>/v1/chat/completions</c> API
/// — openai.com, or a self-hosted runner such as llama.cpp, llama-swap, Ollama,
/// or vLLM. <see cref="BaseUrl" /> and <see cref="Model" /> are required and
/// deployment-specific; <see cref="ApiKey" /> is not, because self-hosted runners
/// generally accept anonymous requests.
/// </summary>
public sealed class OpenAIConfig : ProviderConfig
{
	public override Provider Kind => Provider.OpenAI;

	public string? ApiKey { get; init; }

	/// <summary>
	/// The API root including the version segment, e.g.
	/// "http://10.10.0.20:8080/v1".
	/// </summary>
	public string? BaseUrl { get; init; }

	/// <summary>
	/// Generation budget. Higher than the prompt's own defaults because a
	/// reasoning model spends most of its output on a thinking block that is
	/// discarded before the commit message is parsed out.
	/// </summary>
	public required int MaxTokens { get; init; }

	public override int? MaxTokensOverride => MaxTokens;

	public required string Model { get; init; }

	/// <summary>
	/// HTTP timeout. Higher than the hosted providers' because a self-hosted
	/// runner may have to load its weights from disk before generating a token.
	/// </summary>
	public override required int TimeoutSeconds { get; init; }

	public override string TimeoutSettingKey =>
		CommittyConfigResolver.OPEN_AI_TIMEOUT_KEY;

	public override string? Validate() =>
		string.IsNullOrWhiteSpace(BaseUrl)
			? "OpenAI base URL is required (run `committy config` or set OPENAI_BASE_URL)."
			: string.IsNullOrWhiteSpace(Model)
				? "OpenAI model is required (run `committy config` or set OPENAI_MODEL)."
				: TimeoutSeconds <= 0
					? $"OpenAI timeout must be greater than 0 (got {TimeoutSeconds})."
					: MaxTokens <= 0
						? $"OpenAI max tokens must be greater than 0 (got {MaxTokens})."
						: null;
}

/// <summary>
/// The fully resolved committy configuration: which provider to use, that
/// provider's credentials, and the default output mode.
/// </summary>
public sealed class CommittyConfig
{
	/// <summary>
	/// The HTTP timeout for providers that answer in seconds. Azure and the
	/// self-hosted path override it.
	/// </summary>
	public const int DEFAULT_TIMEOUT_SECONDS = 30;

	public required ProviderConfig Provider { get; init; }

	/// <summary>
	/// The provider setting as given when it names no known provider, so
	/// <see cref="Validate" /> can report it; otherwise null.
	/// <see cref="Provider" /> is then the Azure default.
	/// </summary>
	public string? UnknownProvider { get; init; }

	public bool TitlesOnly { get; init; }

	/// <summary>
	/// Where a truthy <see cref="CommittyConfigResolver.SKIP_KEY" /> came
	/// from (a git config scope such as "command", "local" or "global"), or
	/// null when the hook should run. Only the hook reads it; running
	/// committy by hand is an explicit request.
	/// </summary>
	public string? SkipScope { get; init; }

	/// <inheritdoc cref="ProviderConfig.MaxTokensOverride" />
	public int? MaxTokensOverride => Provider.MaxTokensOverride;

	/// <inheritdoc cref="ProviderConfig.TimeoutSeconds" />
	public int TimeoutSeconds => Provider.TimeoutSeconds;

	/// <inheritdoc cref="ProviderConfig.TimeoutSettingKey" />
	public string? TimeoutSettingKey => Provider.TimeoutSettingKey;

	/// <summary>
	/// Returns a human-readable error if the selected provider is
	/// misconfigured, else null.
	/// </summary>
	public string? Validate() =>
		UnknownProvider is not null
			? $"Unknown provider '{UnknownProvider}' (expected {CommittyConfigResolver.PROVIDER_NAMES}). Check --provider, {CommittyConfigResolver.PROVIDER_KEY} and $COMMITTY_PROVIDER."
			: Provider.Validate();
}
