using System.Globalization;

namespace ComplianceWatch.Platform;

/// <summary>
/// Every threshold and every address the app needs, read once at boot from environment
/// variables (CONVENTIONS: every threshold is a setting with an env override). The names
/// match the Django settings they replace where one existed. Bounds are enforced here, so a
/// mistyped value stops the boot instead of weakening a control.
/// </summary>
public sealed record Settings
{
    /// <summary>local, test or production. Production refuses mocks, E2E mode and missing identity settings.</summary>
    public required string Environment { get; init; }
    public bool IsProduction => Environment == "production";

    public required string DatabaseUrl { get; init; }
    public required string MigratorDatabaseUrl { get; init; }
    /// <summary>Cloud SQL IAM database authentication: the password is a short-lived Google token.</summary>
    public bool DbIamAuth { get; init; }
    /// <summary>The database server's CA certificates as PEM. Set, the connection is verified against them.</summary>
    public string DbServerCa { get; init; } = "";
    /// <summary>
    /// The most database connections one process holds. Every instance has a pool of its own,
    /// so the instances together must stay under the database's connection limit: at 30, ten
    /// API instances and two workers hold 360 at most. A request that finds the pool empty
    /// waits for a connection.
    /// </summary>
    public int DbPoolMaxSize { get; init; } = 30;

    /// <summary>The address people open, for example https://compliance.seb.internal. The API sits under /api on it (ADR 0068).</summary>
    public required string AppBaseUrl { get; init; }

    public string EntraTenantId { get; init; } = "";
    public string EntraClientId { get; init; } = "";
    /// <summary>Only where the federated credential is not set up. Read from Secret Manager, never logged.</summary>
    public string EntraClientSecret { get; init; } = "";
    /// <summary>Use the service account's Google ID token as the Entra client assertion (workload identity federation, ADR 0072).</summary>
    public bool EntraFederatedCredential { get; init; }
    /// <summary>
    /// E2E only: the address of the test OpenID Connect provider that plays Entra ID
    /// (frontend/tests/e2e/support/start-backend-seb.sh). Empty everywhere else, so people sign
    /// in at Entra ID's own authority for ENTRA_TENANT_ID. Accepted only with E2E_MODE outside
    /// production, which production refuses on its own.
    /// </summary>
    public string EntraAuthorityOverride { get; init; } = "";
    /// <summary>The issuer people sign in at: Entra ID's v2.0 authority for the tenant, or the E2E override.</summary>
    public string EntraAuthority => EntraAuthorityOverride.Length > 0
        ? EntraAuthorityOverride
        : $"https://login.microsoftonline.com/{EntraTenantId}/v2.0";
    /// <summary>The Conditional Access authentication context a step-up must satisfy (ID-06 as amended).</summary>
    public string StepUpAuthContext { get; init; } = "c1";
    public int StepUpFreshnessMinutes { get; init; } = 5;
    public int SessionIdleMinutes { get; init; } = 30;
    public int SessionAbsoluteHours { get; init; } = 10;

    /// <summary>The audience a Google ID token from an agent must carry (machine sign-in, ADR 0074).</summary>
    public string MachineAudience { get; init; } = "";
    /// <summary>
    /// The Entra Application ID URI of the API, `api://client-id` by default. A v2.0 access token
    /// names the API's client id as audience, so for any other form of URI give the client id here.
    /// </summary>
    public string EntraApiAudience { get; init; } = "";

    /// <summary>
    /// The address ranges of the proxies in front of the API, as CIDRs. Set, X-Forwarded-For
    /// and X-Forwarded-Proto count only when the direct peer is inside them, and the client
    /// address is the first one from the right that is not. Empty, they count from any peer:
    /// on Cloud Run the only peer a container has is Google's front end, whose address Google
    /// does not document.
    /// </summary>
    public IReadOnlyList<System.Net.IPNetwork> ForwardedTrustedNetworks { get; init; } = [];
    /// <summary>The largest request body a route that takes JSON reads. A file upload has its own limit.</summary>
    public int RequestBodyMaxBytes { get; init; } = 2 * 1024 * 1024;

    public int ApiBudgetMs { get; init; } = 250;
    public int PageSizeDefault { get; init; } = 20;
    public int PageSizeMax { get; init; } = 100;
    public int FeedbackPerHour { get; init; } = 20;

    /// <summary>How many times the worker delivers an outbox event whose handler fails, before it leaves it for a person to retry.</summary>
    public int OutboxMaxAttempts { get; init; } = 10;
    /// <summary>The wait after an event's first failed delivery. It doubles with every further failure.</summary>
    public int OutboxRetryBackoffSeconds { get; init; } = 60;
    /// <summary>How many outbox events one worker delivers at a time, so a long handler holds only its own event.</summary>
    public int OutboxConcurrency { get; init; } = 4;
    /// <summary>How long a worker loop waits after an error outside a handler or a job, such as a lost database connection, before its next turn.</summary>
    public int WorkerErrorWaitSeconds { get; init; } = 10;

    public bool MockAdapters { get; init; }
    public bool E2EMode { get; init; }

    public string GcpProject { get; init; } = "";
    /// <summary>Where Gemini models are called. The EU multi-region keeps processing in the EU (ADR 0073).</summary>
    public string GeminiLocation { get; init; } = "eu";
    public string GeminiModel { get; init; } = "gemini-2.5-pro";
    public string EmbeddingModel { get; init; } = "gemini-embedding-001";
    public int EmbeddingDimensions { get; init; } = 1024;
    /// <summary>How long one call to the embedding model may take before it is given up.</summary>
    public int EmbeddingTimeoutMs { get; init; } = 10_000;
    public string StorageBucket { get; init; } = "";
    public string LocalStoragePath { get; init; } = "";
    public string ScannerHost { get; init; } = "";
    public int ScannerPort { get; init; } = 3310;
    /// <summary>The longest one scan may take, from the connect to the scanner's answer.</summary>
    public int ScannerTimeoutSeconds { get; init; } = 60;
    public string SmtpHost { get; init; } = "";
    public int SmtpPort { get; init; } = 25;
    public string MailFrom { get; init; } = "";
    public string AppVersion { get; init; } = "dev";
    /// <summary>projects/P/locations/L/keyRings/R/cryptoKeys/K: encrypts the data protection keys at rest.</summary>
    public string DataProtectionKmsKey { get; init; } = "";

    public static Settings Load(IConfiguration config)
    {
        string Str(string key, string fallback = "") => config[key] is { Length: > 0 } v ? v : fallback;
        bool Bool(string key, bool fallback = false) => config[key] is { Length: > 0 } v
            ? v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1"
            : fallback;
        int Int(string key, int fallback, int min, int max)
        {
            if (config[key] is not { Length: > 0 } raw) return fallback;
            var value = int.Parse(raw, CultureInfo.InvariantCulture);
            if (value < min || value > max)
                throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
            return value;
        }

        var settings = new Settings
        {
            Environment = Str("CW_ENVIRONMENT", "local"),
            DatabaseUrl = Str("DATABASE_URL", "postgres://cw_app:cw-app-dev-only@localhost:5432/compliance_watch"),
            MigratorDatabaseUrl = Str("MIGRATOR_DATABASE_URL", "postgres://cw_migrator:cw-migrator-dev-only@localhost:5432/compliance_watch"),
            DbIamAuth = Bool("DB_IAM_AUTH"),
            DbServerCa = Str("DB_SERVER_CA"),
            DbPoolMaxSize = Int("DB_POOL_MAX_SIZE", 30, 1, 1000),
            AppBaseUrl = Str("APP_BASE_URL", "http://localhost:3000").TrimEnd('/'),
            EntraTenantId = Str("ENTRA_TENANT_ID"),
            EntraClientId = Str("ENTRA_CLIENT_ID"),
            EntraClientSecret = Str("ENTRA_CLIENT_SECRET"),
            EntraFederatedCredential = Bool("ENTRA_FEDERATED_CREDENTIAL"),
            EntraAuthorityOverride = Str("ENTRA_AUTHORITY").TrimEnd('/'),
            StepUpAuthContext = Str("STEP_UP_AUTH_CONTEXT", "c1"),
            StepUpFreshnessMinutes = Int("STEP_UP_FRESHNESS_MINUTES", 5, 1, 15),
            SessionIdleMinutes = Int("SESSION_IDLE_MINUTES", 30, 5, 240),
            SessionAbsoluteHours = Int("SESSION_ABSOLUTE_HOURS", 10, 1, 24),
            MachineAudience = Str("MACHINE_AUDIENCE"),
            EntraApiAudience = Str("ENTRA_API_AUDIENCE"),
            ForwardedTrustedNetworks = Str("FORWARDED_TRUSTED_NETWORKS")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(System.Net.IPNetwork.Parse).ToList(),
            RequestBodyMaxBytes = Int("REQUEST_BODY_MAX_BYTES", 2 * 1024 * 1024, 64 * 1024, 30_000_000),
            ApiBudgetMs = Int("API_BUDGET_MS", 250, 50, 5000),
            PageSizeDefault = Int("PAGE_SIZE_DEFAULT", 20, 1, 100),
            PageSizeMax = Int("PAGE_SIZE_MAX", 100, 1, 500),
            FeedbackPerHour = Int("FEEDBACK_PER_HOUR", 20, 1, 1000),
            OutboxMaxAttempts = Int("OUTBOX_MAX_ATTEMPTS", 10, 1, 20),
            OutboxRetryBackoffSeconds = Int("OUTBOX_RETRY_BACKOFF_S", 60, 1, 3600),
            OutboxConcurrency = Int("OUTBOX_CONCURRENCY", 4, 1, 32),
            WorkerErrorWaitSeconds = Int("WORKER_ERROR_WAIT_SECONDS", 10, 1, 600),
            MockAdapters = Bool("MOCK_ADAPTERS"),
            E2EMode = Bool("E2E_MODE"),
            GcpProject = Str("GCP_PROJECT"),
            GeminiLocation = Str("GEMINI_LOCATION", "eu"),
            GeminiModel = Str("GEMINI_MODEL", "gemini-2.5-pro"),
            EmbeddingModel = Str("EMBEDDING_MODEL", "gemini-embedding-001"),
            EmbeddingDimensions = Int("EMBEDDING_DIMENSIONS", 1024, 1024, 1024),
            EmbeddingTimeoutMs = Int("EMBEDDING_TIMEOUT_MS", 10_000, 100, 120_000),
            StorageBucket = Str("STORAGE_BUCKET"),
            LocalStoragePath = Str("LOCAL_STORAGE_PATH"),
            ScannerHost = Str("SCANNER_HOST"),
            ScannerPort = Int("SCANNER_PORT", 3310, 1, 65535),
            ScannerTimeoutSeconds = Int("SCANNER_TIMEOUT_SECONDS", 60, 1, 3600),
            SmtpHost = Str("SMTP_HOST"),
            SmtpPort = Int("SMTP_PORT", 25, 1, 65535),
            MailFrom = Str("MAIL_FROM"),
            AppVersion = Str("APP_VERSION", "dev"),
            DataProtectionKmsKey = Str("DATA_PROTECTION_KMS_KEY"),
        };
        settings.Guard();
        return settings;
    }

    /// <summary>The boot guards (playbook 11.1). A deployed process never runs on test shortcuts.</summary>
    private void Guard()
    {
        if (Environment is not ("local" or "test" or "production"))
            throw new InvalidOperationException($"CW_ENVIRONMENT must be local, test or production, not '{Environment}'");
        // A test identity provider in place of Entra ID would let anyone mint a sign-in.
        if (EntraAuthorityOverride.Length > 0 && (!E2EMode || IsProduction))
            throw new InvalidOperationException("ENTRA_AUTHORITY is for E2E only: it needs E2E_MODE and is refused in production");
        if (!IsProduction) return;
        if (MockAdapters) throw new InvalidOperationException("MOCK_ADAPTERS is refused in production");
        if (E2EMode) throw new InvalidOperationException("E2E_MODE is refused in production");
        if (!AppBaseUrl.StartsWith("https://", StringComparison.Ordinal))
            throw new InvalidOperationException("APP_BASE_URL must be https in production");
        if (EntraTenantId.Length == 0 || EntraClientId.Length == 0)
            throw new InvalidOperationException("ENTRA_TENANT_ID and ENTRA_CLIENT_ID are required in production");
        if (!EntraFederatedCredential && EntraClientSecret.Length == 0)
            throw new InvalidOperationException("Set ENTRA_FEDERATED_CREDENTIAL or ENTRA_CLIENT_SECRET in production");
        if (DbServerCa.Length == 0)
            throw new InvalidOperationException("DB_SERVER_CA is required in production, so the database's certificate is verified");
        if (MachineAudience.Length == 0)
            throw new InvalidOperationException("MACHINE_AUDIENCE is required in production");
        if (DataProtectionKmsKey.Length == 0)
            throw new InvalidOperationException("DATA_PROTECTION_KMS_KEY is required in production");
        if (StorageBucket.Length == 0 || LocalStoragePath.Length > 0)
            throw new InvalidOperationException("Production stores files in STORAGE_BUCKET only");
        // Which Gemini version processes inside the EU changes by model; SEB names it (docs/seb/SPEC.md, O-03).
        if (System.Environment.GetEnvironmentVariable("GEMINI_MODEL") is null or "")
            throw new InvalidOperationException("Set GEMINI_MODEL in production to a model the EU endpoint serves");
    }

    /// <summary>
    /// What one process cannot do its work without in production, checked at its boot on top of
    /// the guards every process shares. The command is the one Program.cs runs: api, worker,
    /// migrate or file-library-baseline.
    /// </summary>
    public void GuardProcess(string command)
    {
        if (!IsProduction) return;
        // The API and the worker both call Gemini, in SEB's own project.
        if (command is "api" or "worker" && GcpProject.Length == 0)
            throw new InvalidOperationException($"GCP_PROJECT is required for the {command} in production");
        if (command != "worker") return;
        // Only the worker scans evidence, on its ClamAV sidecar. Without a scanner every file would stay pending.
        if (ScannerHost.Length == 0)
            throw new InvalidOperationException("SCANNER_HOST is required for the worker in production");
        // Only the worker sends mail. Without a server every notification, reminder and briefing would fail.
        if (SmtpHost.Length == 0 || MailFrom.Length == 0)
            throw new InvalidOperationException("SMTP_HOST and MAIL_FROM are required for the worker in production");
    }
}
