using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.Infrastructure.Services;

public class IdentityService(
    UserManager<IdentityUser> userManager,
    AppDbContext db,
    IUserSessionService sessions,
    IConfiguration configuration,
    TimeProvider clock) : IIdentityService
{
    private const string TakenOverAuditAction = "account.taken_over_by_verified_email";

    public async Task<(bool Success, Guid UserId, string[] Errors)> CreateUserAsync(
        string email, string password, string role, string? firstName = null)
    {
        IdentityUser user = new() { UserName = email, Email = email };
        IdentityResult result = await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
            return (false, Guid.Empty, result.Errors.Select(e => e.Description).ToArray());

        await userManager.AddToRoleAsync(user, role);
        if (firstName is not null)
            await userManager.AddClaimAsync(user, new Claim(JwtRegisteredClaimNames.GivenName, firstName));

        return (true, Guid.Parse(user.Id), []);
    }

    /// <summary>
    /// The account with this address. D68 (PD210): MySQL compares without accents, width or invisible characters, so its answer
    /// can be the account of an address that only looks like this one, whose owner is somebody else. Whether an address is
    /// taken still asks MySQL's way (<see cref="UserManager{TUser}.FindByEmailAsync"/>), so no two accounts look alike.
    /// </summary>
    private async Task<IdentityUser?> FindByExactEmailAsync(string email)
    {
        IdentityUser? user = await userManager.FindByEmailAsync(email);
        return string.Equals(user?.NormalizedEmail, userManager.NormalizeEmail(email), StringComparison.Ordinal) ? user : null;
    }

    public async Task<(bool Success, Guid UserId, string? Error)> LoginAsync(string email, string password)
    {
        const string invalid = "Invalid credentials.";
        IdentityUser? user = await FindByExactEmailAsync(email);
        if (user is null) return (false, Guid.Empty, invalid);

        // A locked-out account (e.g. after account erasure) can never log in. CheckPasswordAsync
        // alone does NOT enforce lockout, so this check is required.
        if (await userManager.IsLockedOutAsync(user)) return (false, Guid.Empty, invalid);

        bool valid = await userManager.CheckPasswordAsync(user, password);
        return valid ? (true, Guid.Parse(user.Id), null) : (false, Guid.Empty, invalid);
    }

    public async Task<bool> CanSignInAsync(Guid userId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        return user is not null && !await userManager.IsLockedOutAsync(user);
    }

    public async Task<string?> CreateAccessTokenAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || await userManager.IsLockedOutAsync(user)) return null;

        IList<string> roles = await userManager.GetRolesAsync(user);
        IList<Claim> userClaims = await userManager.GetClaimsAsync(user);
        return GenerateJwt(user, sessionId, roles, userClaims);
    }

    public async Task DisableLoginAsync(Guid userId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return;

        await userManager.SetLockoutEnabledAsync(user, true);
        // Far-future but within MySQL's datetime range (DateTimeOffset.MaxValue can overflow it).
        await userManager.SetLockoutEndDateAsync(user, new DateTimeOffset(9999, 12, 31, 23, 59, 59, TimeSpan.Zero));
        // An open session must not outlive the lockout (D68, SE5): none can renew, and their access tokens stop too.
        await sessions.EndAllAsync(userId, SessionEndReason.AccountBlocked, null, ct);
    }

    public async Task EnableLoginAsync(Guid userId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return;

        // Clears the lockout end date DisableLoginAsync set. Lockout *capability* stays enabled
        // for future use — only the current lockout is lifted, not the account's ability to be
        // locked out again later.
        await userManager.SetLockoutEndDateAsync(user, null);
    }

    public async Task DeleteUserAsync(Guid userId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return;
        await userManager.DeleteAsync(user);
    }

    public async Task<(bool Success, string? Token, string? Error)> GeneratePasswordResetTokenAsync(string email)
    {
        IdentityUser? user = await FindByExactEmailAsync(email);
        if (user is null)
            return (true, null, null); // don't reveal user existence

        string token = await userManager.GeneratePasswordResetTokenAsync(user);
        return (true, token, null);
    }

    public async Task<(bool Success, string[] Errors, bool TokenInvalid)> ResetPasswordAsync(
        string email, string token, string newPassword)
    {
        IdentityUser? user = await FindByExactEmailAsync(email);
        if (user is null)
            return (false, ["Invalid reset request."], true);

        // One transaction (D68, SE5): the new password, the confirmed address and the end of every session hold together.
        // The user manager and the sessions use this request's context, so they are all part of it.
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync();
        IdentityResult result = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (result.Succeeded && !user.EmailConfirmed)
        {
            // SE9: the link was sent to this address and came back, which proves it as a confirmation link does.
            user.EmailConfirmed = true;
            result = await userManager.UpdateAsync(user);
        }
        if (result.Succeeded)
        {
            IReadOnlyList<Guid> ended = await sessions.EndAllInTransactionAsync(
                Guid.Parse(user.Id), SessionEndReason.PasswordReset, null, CancellationToken.None);
            await transaction.CommitAsync();
            await sessions.StopAccessTokensAsync(ended, CancellationToken.None);
            return (true, [], false);
        }

        bool tokenInvalid = result.Errors.Any(e => e.Code == "InvalidToken");
        return (false, result.Errors.Select(e => e.Description).ToArray(), tokenInvalid);
    }

    public async Task<(bool Success, string[] Errors)> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, Guid? keepSessionId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return (false, ["User not found."]);

        // One transaction, as in ResetPasswordAsync: a changed password never leaves another device signed in (SE5).
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(ct);
        IdentityResult result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded) return (false, result.Errors.Select(e => e.Description).ToArray());

        IReadOnlyList<Guid> ended = await sessions.EndAllInTransactionAsync(
            userId, SessionEndReason.PasswordChanged, keepSessionId, ct);
        await transaction.CommitAsync(ct);
        await sessions.StopAccessTokensAsync(ended, CancellationToken.None);
        return (true, []);
    }

    public async Task<string> GenerateEmailConfirmationTokenAsync(Guid userId)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"User {userId} not found.");
        return await userManager.GenerateEmailConfirmationTokenAsync(user);
    }

    public async Task<(bool Success, string[] Errors)> ConfirmEmailAsync(
        Guid userId, string token, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return (false, ["Invalid confirmation request."]);

        IdentityResult result = await userManager.ConfirmEmailAsync(user, token);
        return result.Succeeded
            ? (true, [])
            : (false, result.Errors.Select(e => e.Description).ToArray());
    }

    public async Task<bool> IsEmailConfirmedAsync(Guid userId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        return user?.EmailConfirmed ?? false;
    }

    public async Task<string?> GetUserEmailAsync(Guid userId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        return user?.Email;
    }

    public async Task<Guid?> FindUserIdAsync(string email, CancellationToken ct)
    {
        IdentityUser? user = await FindByExactEmailAsync(email);
        if (user is null) return null;
        return Guid.TryParse(user.Id, out Guid id) ? id : null;
    }

    public async Task<IReadOnlyList<string>> GetUserRolesAsync(Guid userId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return [];
        // GetRolesAsync returns IList<string>, which does not implicitly convert to
        // IReadOnlyList<string> despite List<T> satisfying both at runtime.
        IList<string> roles = await userManager.GetRolesAsync(user);
        return roles.ToList();
    }

    public async Task<string?> GetUserDisplayNameAsync(string email, CancellationToken ct)
    {
        IdentityUser? user = await FindByExactEmailAsync(email);
        if (user is null) return null;

        IList<Claim> claims = await userManager.GetClaimsAsync(user);
        return claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.GivenName)?.Value;
    }

    public async Task<IReadOnlyDictionary<Guid, string?>> GetAccountGivenNamesAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        Dictionary<Guid, string?> names = [];
        if (userIds.Count == 0) return names;

        List<string> ids = userIds.Select(id => id.ToString()).Distinct().ToList();
        List<IdentityUser> users = await userManager.Users.Where(u => ids.Contains(u.Id)).ToListAsync(ct);
        foreach (IdentityUser user in users)
        {
            IList<Claim> claims = await userManager.GetClaimsAsync(user);
            names[Guid.Parse(user.Id)] = claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.GivenName)?.Value;
        }
        return names;
    }

    public async Task SetUserGivenNameAsync(Guid userId, string givenName, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return;

        IList<Claim> claims = await userManager.GetClaimsAsync(user);
        Claim? existing = claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.GivenName);
        Claim updated = new(JwtRegisteredClaimNames.GivenName, givenName);

        if (existing is null)
            await userManager.AddClaimAsync(user, updated);
        else if (existing.Value != givenName)
            await userManager.ReplaceClaimAsync(user, existing, updated);
    }

    public async Task<(bool Success, Guid UserId, string[] Errors)> CreateOAuthUserAsync(
        string email, string role, string? firstName)
    {
        // Create the Identity user with no password — they will always sign in via OAuth.
        IdentityUser user = new() { UserName = email, Email = email, EmailConfirmed = true };
        IdentityResult result = await userManager.CreateAsync(user);

        if (!result.Succeeded)
            return (false, Guid.Empty, result.Errors.Select(e => e.Description).ToArray());

        await userManager.AddToRoleAsync(user, role);
        if (firstName is not null)
            await userManager.AddClaimAsync(user, new Claim(JwtRegisteredClaimNames.GivenName, firstName));

        return (true, Guid.Parse(user.Id), []);
    }

    public async Task<Guid?> FindUserIdByLoginAsync(string provider, string providerUserId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByLoginAsync(provider, providerUserId);
        if (user is null) return null;
        return Guid.TryParse(user.Id, out Guid id) ? id : null;
    }

    public async Task<bool> AddLoginAsync(Guid userId, string provider, string providerUserId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return false;

        // The display name is the provider's own name: never the person's name or email.
        IdentityResult result = await userManager.AddLoginAsync(user, new UserLoginInfo(provider, providerUserId, provider));
        return result.Succeeded;
    }

    public async Task<bool> TakeOverUnconfirmedAccountAsync(
        Guid userId, string provider, string providerUserId, CancellationToken ct)
    {
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(ct);
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.EmailConfirmed) return false;

        // Any step that fails leaves here, and the transaction is rolled back. A concurrent change is such a failure:
        // each of these saves checks the user's concurrency stamp.
        if (!(await userManager.RemovePasswordAsync(user)).Succeeded) return false;
        foreach (UserLoginInfo login in await userManager.GetLoginsAsync(user))
            if (!(await userManager.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey)).Succeeded) return false;
        if (!(await userManager.AddLoginAsync(user, new UserLoginInfo(provider, providerUserId, provider))).Succeeded) return false;
        user.EmailConfirmed = true;
        // Saves the confirmation too. The new stamp ends every reset and email-change link sent before now.
        if (!(await userManager.UpdateSecurityStampAsync(user)).Succeeded) return false;

        IReadOnlyList<Guid> ended = await sessions.EndAllInTransactionAsync(userId, SessionEndReason.AccountTakenOver, null, ct);
        IList<string> roles = await userManager.GetRolesAsync(user);
        // Written here and not by AuditLogBehavior: only this kind of sign-in is audited, the caller isn't signed in yet,
        // and the row must hold or fall with the change. The provider's name only, never its account id.
        db.AuditLogEntries.Add(AuditLogEntry.Create(
            actorUserId: userId,
            actorRole: roles.FirstOrDefault() ?? string.Empty,
            action: TakenOverAuditAction,
            targetType: "User",
            targetId: userId,
            metadata: JsonSerializer.Serialize(new { method = provider })));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        await sessions.StopAccessTokensAsync(ended, CancellationToken.None);
        return true;
    }

    public async Task<ExternalLoginMatch> GetLoginMatchAsync(
        Guid userId, string provider, string providerUserId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return ExternalLoginMatch.None;

        IList<UserLoginInfo> logins = await userManager.GetLoginsAsync(user);
        UserLoginInfo? stored = logins.FirstOrDefault(l => l.LoginProvider == provider);
        if (stored is null) return ExternalLoginMatch.None;
        return string.Equals(stored.ProviderKey, providerUserId, StringComparison.Ordinal)
            ? ExternalLoginMatch.Same
            : ExternalLoginMatch.Different;
    }

    public async Task<IReadOnlyList<string>> GetLoginProvidersAsync(Guid userId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return [];

        IList<UserLoginInfo> logins = await userManager.GetLoginsAsync(user);
        return logins.Select(l => l.LoginProvider).Distinct().ToList();
    }

    public async Task<bool> HasPasswordAsync(Guid userId, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        return user is not null && await userManager.HasPasswordAsync(user);
    }

    public async Task<bool> CheckPasswordAsync(Guid userId, string password, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        return user is not null && await userManager.CheckPasswordAsync(user, password);
    }

    public async Task<(bool Success, string? Token, string[] Errors, bool EmailTaken)> GenerateChangeEmailTokenAsync(
        Guid userId, string currentPassword, string newEmail, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return (false, null, ["User not found."], false);

        bool passwordValid = await userManager.CheckPasswordAsync(user, currentPassword);
        if (!passwordValid) return (false, null, ["Incorrect password."], false);

        return await IssueChangeEmailTokenAsync(user, newEmail);
    }

    public async Task<(bool Success, string? Token, string[] Errors, bool EmailTaken)> GenerateChangeEmailTokenForPasswordlessAsync(
        Guid userId, string newEmail, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return (false, null, ["User not found."], false);

        // An account with a password changes its email with that password, never through here.
        if (await userManager.HasPasswordAsync(user)) return (false, null, ["Incorrect password."], false);

        return await IssueChangeEmailTokenAsync(user, newEmail);
    }

    private async Task<(bool Success, string? Token, string[] Errors, bool EmailTaken)> IssueChangeEmailTokenAsync(
        IdentityUser user, string newEmail)
    {
        if (string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase))
            return (false, null, ["New email must be different from your current email."], false);

        IdentityUser? existing = await userManager.FindByEmailAsync(newEmail);
        if (existing is not null) return (false, null, ["That email is already in use."], true);

        string token = await userManager.GenerateChangeEmailTokenAsync(user, newEmail);
        return (true, token, [], false);
    }

    public async Task<string[]> ValidatePasswordAsync(Guid userId, string password, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return ["User not found."];

        List<string> errors = [];
        foreach (IPasswordValidator<IdentityUser> validator in userManager.PasswordValidators)
        {
            IdentityResult result = await validator.ValidateAsync(userManager, user, password);
            if (!result.Succeeded) errors.AddRange(result.Errors.Select(e => e.Description));
        }
        return errors.ToArray();
    }

    public async Task<(bool Success, string[] Errors)> AddPasswordAsync(Guid userId, string newPassword, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return (false, ["User not found."]);

        // Identity refuses an account that already has a password (UserAlreadyHasPassword).
        IdentityResult result = await userManager.AddPasswordAsync(user, newPassword);
        return result.Succeeded
            ? (true, [])
            : (false, result.Errors.Select(e => e.Description).ToArray());
    }

    public async Task<(bool Success, string[] Errors, bool TokenInvalid, bool EmailTaken)> ConfirmChangeEmailAsync(
        Guid userId, string newEmail, string token, CancellationToken ct)
    {
        IdentityUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return (false, ["Invalid confirmation request."], true, false);

        // Re-checked here (not just at request time) to close the race where someone else
        // claims the address between the request and this confirmation.
        IdentityUser? existing = await userManager.FindByEmailAsync(newEmail);
        if (existing is not null && existing.Id != user.Id)
            return (false, ["That email is already in use."], false, true);

        IdentityResult result = await userManager.ChangeEmailAsync(user, newEmail, token);
        if (!result.Succeeded)
        {
            bool tokenInvalid = result.Errors.Any(e => e.Code == "InvalidToken");
            return (false, result.Errors.Select(e => e.Description).ToArray(), tokenInvalid, false);
        }

        await userManager.SetUserNameAsync(user, newEmail);

        return (true, [], false, false);
    }

    public async Task<IReadOnlyList<string>> GetEmailsInRoleAsync(string role, CancellationToken ct)
    {
        IList<IdentityUser> users = await userManager.GetUsersInRoleAsync(role);
        return users
            .Select(u => u.Email)
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e!)
            .ToList();
    }

    private string GenerateJwt(
        IdentityUser user, Guid sessionId, IList<string> roles, IList<Claim> userClaims)
    {
        string secretKey = configuration["Jwt:SecretKey"]!;
        string issuer = configuration["Jwt:Issuer"]!;
        string audience = configuration["Jwt:Audience"]!;
        int expiryMins = configuration.GetValue<int>("Jwt:AccessTokenExpiryMinutes");

        SymmetricSecurityKey key = new(Encoding.UTF8.GetBytes(secretKey));
        SigningCredentials creds = new(key, SecurityAlgorithms.HmacSha256);

        List<Claim> tokenClaims =
        [
            new(JwtRegisteredClaimNames.Sub,   user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email!),
            new(JwtRegisteredClaimNames.Jti,   Guid.NewGuid().ToString()),
            // SE4: which session this token belongs to, so ending the session refuses it at once.
            new(JwtRegisteredClaimNames.Sid,   sessionId.ToString()),
            new("email_verified", user.EmailConfirmed ? "true" : "false"),
        ];

        tokenClaims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        // The template also issued a tenant_id claim for the caller's studio. SynthCrate has one global catalog
        // and no tenant (P2); ownership is checked per row (OwnershipGuard), never from a claim.
        tokenClaims.AddRange(userClaims);

        JwtSecurityToken token = new(
            issuer: issuer,
            audience: audience,
            claims: tokenClaims,
            expires: clock.GetUtcNow().UtcDateTime.AddMinutes(expiryMins),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
