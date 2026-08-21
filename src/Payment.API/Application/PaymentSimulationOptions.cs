namespace Payment.API.Application;

/// <summary>
/// There is no real payment gateway here, so the outcome is simulated. These
/// settings come from appsettings.json / environment variables.
/// </summary>
public class PaymentSimulationOptions
{
    public const string SectionName = "PaymentSimulation";

    /// <summary>
    /// The controlled test hook: any order at or above this amount is always declined.
    /// This is what the README's "payment failure" demo uses - a deterministic rule is
    /// far more useful in a demo than a coin flip, because the result is repeatable.
    /// </summary>
    public decimal DeclineAtOrAboveAmount { get; set; } = 5000m;

    /// <summary>
    /// Optional extra realism: when enabled, orders below the threshold still fail
    /// randomly with the probability below. Off by default so demos stay predictable.
    /// </summary>
    public bool RandomFailuresEnabled { get; set; } = false;

    /// <summary>Chance of success when random failures are enabled (0.8 = 80% success).</summary>
    public double SuccessRate { get; set; } = 0.8;
}
