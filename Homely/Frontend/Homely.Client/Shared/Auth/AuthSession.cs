namespace Homely.Client.Shared.Auth;

public static class AuthSession
{
    public static string AccessToken { get; private set; } = string.Empty;
    public static string RefreshToken { get; private set; } = string.Empty;
    public static long UserId { get; private set; }
    public static string Username { get; private set; } = string.Empty;
    public static string Email { get; private set; } = string.Empty;
    public static string FullName { get; private set; } = string.Empty;
    public static string Role { get; private set; } = string.Empty;

    public static bool IsLoggedIn => !string.IsNullOrWhiteSpace(AccessToken);
    public static bool IsAdmin => string.Equals(Role, "ADMIN", StringComparison.OrdinalIgnoreCase);

    public static void SetSession(
        string accessToken,
        string refreshToken,
        long userId,
        string username,
        string email,
        string fullName,
        string role)
    {
        AccessToken = accessToken;
        RefreshToken = refreshToken;
        UserId = userId;
        Username = username;
        Email = email;
        FullName = fullName;
        Role = role.ToUpperInvariant();
    }

    public static void UpdateTokens(string accessToken, string refreshToken)
    {
        AccessToken = accessToken;
        RefreshToken = refreshToken;
    }

    public static void Clear()
    {
        AccessToken = string.Empty;
        RefreshToken = string.Empty;
        UserId = 0;
        Username = string.Empty;
        Email = string.Empty;
        FullName = string.Empty;
        Role = string.Empty;
    }
}
