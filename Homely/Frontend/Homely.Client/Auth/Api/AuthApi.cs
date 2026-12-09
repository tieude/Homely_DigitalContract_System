using Homely.Client.Auth.Dtos;
using Homely.Client.Shared.Api;
using Homely.Client.Shared.Auth;
using Homely.Client.Shared.Dtos;

namespace Homely.Client.Auth.Api;

public static class AuthApi
{
    public static async Task<LoginResponse> LoginAsync(string identifier, string password)
    {
        var res = await BaseApiClient.PostAsync<LoginResponse>("/api/auth/login", new LoginRequest
        {
            Identifier = identifier,
            Password = password
        }) ?? throw new ApiException(500, "Không nhận được phản hồi đăng nhập.");

        var u = res.User;
        AuthSession.SetSession(
            res.AccessToken,
            res.RefreshToken,
            u?.UserId ?? 0,
            u?.Username ?? identifier,
            u?.Email ?? string.Empty,
            u?.FullName ?? res.FullName,
            u?.Role ?? res.Role
        );
        return res;
    }

    public static Task<RegisterResponse?> RegisterAsync(RegisterRequest req) =>
        BaseApiClient.PostAsync<RegisterResponse>("/api/auth/register", req);

    public static Task<RegisterResponse?> ResendRegisterOtpAsync(long userId) =>
        BaseApiClient.PostAsync<RegisterResponse>("/api/auth/register/resend-otp", new { user_id = userId });

    public static Task<VerifyOtpResponse?> VerifyRegisterOtpAsync(long userId, string otpCode) =>
        BaseApiClient.PostAsync<VerifyOtpResponse>("/api/auth/verify-otp", new
        {
            user_id = userId,
            purpose = "REGISTER",
            otp_code = otpCode
        });

    public static Task<ForgotPasswordResponse?> ForgotPasswordAsync(string identifier) =>
        BaseApiClient.PostAsync<ForgotPasswordResponse>("/api/auth/forgot-password", new ForgotPasswordRequest
        {
            Identifier = identifier
        });

    public static Task<MessageResponse?> ResetPasswordAsync(ResetPasswordRequest req) =>
        BaseApiClient.PostAsync<MessageResponse>("/api/auth/reset-password", req);

    public static async Task LogoutAsync()
    {
        try
        {
            if (AuthSession.IsLoggedIn)
            {
                await BaseApiClient.PostAsync<MessageResponse>("/api/auth/logout", new
                {
                    refresh_token = AuthSession.RefreshToken
                });
            }
        }
        catch
        {
            // Ignore network errors on logout and clear local session anyway
        }
        finally
        {
            AuthSession.Clear();
        }
    }
}
