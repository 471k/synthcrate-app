namespace SynthCrate.Application.Plays;

/// <summary>
/// Play ingestion and fraud rules (configuration section <c>Plays</c>, risk-areas P4). **Thresholds are placeholders**
/// (decision F8, Product). <see cref="TokenKey"/> and <see cref="HashPepper"/> come from the environment or Vault,
/// never source; while either is unset the play endpoints answer 503.
/// </summary>
public class PlayOptions
{
    public const string SectionName = "Plays";

    /// <summary>Off by default: a load test on staging comes first (instructions §11; load-tests/play-ingestion.js).</summary>
    public bool IngestionEnabled { get; set; }

    /// <summary>HMAC key for play tokens, base64 (env/Vault). Never in source.</summary>
    public string? TokenKey { get; set; }

    /// <summary>Pepper for IP-prefix and device hashes, base64 (env/Vault). Never in source.</summary>
    public string? HashPepper { get; set; }

    /// <summary>Stored with each row so the pepper can rotate.</summary>
    public int PepperVersion { get; set; } = 1;

    /// <summary>Off until Legal answers F19: no cookie is set or read for plays.</summary>
    public bool UseDeviceCookie { get; set; }

    public int TokenTtlSeconds { get; set; } = 7200;
    public int MinListenSeconds { get; set; } = 30;

    /// <summary>Allowed slack between the server's elapsed time and the claimed listening time.</summary>
    public int TimingToleranceSeconds { get; set; } = 5;

    public int DedupeWindowMinutes { get; set; } = 30;
    public int MaxCountedPerTrackPerDevicePerDay { get; set; } = 5;
    public VelocityOptions Velocity { get; set; } = new();

    /// <summary>How many unprocessed rows one sweep run judges.</summary>
    public int SweepBatchSize { get; set; } = 1000;
}

/// <summary>Velocity caps per hour (placeholders, F8).</summary>
public class VelocityOptions
{
    public int PerAccountPerHour { get; set; } = 60;
    public int PerDevicePerHour { get; set; } = 60;
    public int PerIpPrefixPerHour { get; set; } = 300;
}

/// <summary>Chart rules (configuration section <c>Charts</c>, risk-areas P4.6). Placeholders (F7, F8).</summary>
public class ChartOptions
{
    public const string SectionName = "Charts";

    /// <summary>F7: anonymous plays stay out of charts until Product decides.</summary>
    public bool CountAnonymousPlays { get; set; }

    /// <summary>F7: embed plays stay out of charts until Product decides.</summary>
    public bool CountEmbedPlays { get; set; }

    public int Size { get; set; } = 100;
    public HypeOptions Hype { get; set; } = new();
}

public class HypeOptions
{
    /// <summary>A creator counts as emerging under this many all-time chart-eligible plays (placeholder, F8).</summary>
    public int MaxCreatorPlays { get; set; } = 1000;
}

/// <summary>Retention (configuration section <c>Retention</c>, decision F1, Legal). Unset means nothing is deleted.</summary>
public class RetentionOptions
{
    public const string SectionName = "Retention";

    public int? PlayEventDays { get; set; }
}
