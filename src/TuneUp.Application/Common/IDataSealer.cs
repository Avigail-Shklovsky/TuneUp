namespace TuneUp.Application.Common;

/// <summary>
/// Authenticated encryption for small values: OAuth tokens at rest, short-lived tickets, OAuth flow state.
/// A sealed value can only be opened with the same <paramref name="purpose"/>, and is tamper-proof.
/// </summary>
public interface IDataSealer
{
    /// <param name="purpose">Isolates uses from each other, e.g. a ticket can never be opened as a token.</param>
    /// <param name="lifetime">If set, the value can't be opened after this much time.</param>
    string Seal(string purpose, string plaintext, TimeSpan? lifetime = null);

    /// <summary>False if the value was tampered with, sealed for another purpose, or expired.</summary>
    bool TryUnseal(string purpose, string sealedValue, out string plaintext);
}
