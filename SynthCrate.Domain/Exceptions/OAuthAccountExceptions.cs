namespace SynthCrate.Domain.Exceptions;

/// <summary>
/// D68 (SE13): the person proved a Google or Apple account that no SynthCrate account belongs to, so the page may offer to
/// create one (code <c>NO_ACCOUNT</c>). Never thrown for a locked-out or erased account: that keeps the same sentence
/// without the code, and is never offered a second account.
/// </summary>
public class NoOAuthAccountException(string message) : BusinessRuleViolationException(message);

/// <summary>
/// D68 (SE13): sign-up with a Google or Apple account that already has a SynthCrate account (code
/// <c>ALREADY_REGISTERED</c>), so the page signs in instead. The person holds that provider account: nothing is revealed.
/// </summary>
public class AlreadyRegisteredException(string message) : BusinessRuleViolationException(message);
