namespace SynthCrate.Contracts.Requests;

/// <summary>Local dev sign-in (dev auto sign-in, 2026-11-29): the seeded demo account to sign in as, by role.</summary>
public record DevSignInRequest(string Role);
