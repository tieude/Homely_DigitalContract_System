using System.Text.Json.Serialization;

namespace Homely.Client.Auth.Dtos;

public sealed class LoginRequest
{
    [JsonPropertyName("identifier")]
    public string Identifier { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;

    [JsonPropertyName("device_info")]
    public string DeviceInfo { get; set; } = "Homely WinForms Client";
}

public sealed class UserSummaryDto
{
    [JsonPropertyName("user_id")]
    public long UserId { get; set; }

    [JsonPropertyName("username")]
    public string? Username { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("full_name")]
    public string FullName { get; set; } = string.Empty;

    [JsonPropertyName("phone")]
    public string? Phone { get; set; }

    [JsonPropertyName("cccd_masked")]
    public string? CccdMasked { get; set; }

    [JsonPropertyName("role")]
    public string Role { get; set; } = "USER";
}

public sealed class LoginResponse
{
    [JsonPropertyName("access_token")]
    public string AccessToken { get; set; } = string.Empty;

    [JsonPropertyName("refresh_token")]
    public string RefreshToken { get; set; } = string.Empty;

    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;

    [JsonPropertyName("full_name")]
    public string FullName { get; set; } = string.Empty;

    [JsonPropertyName("user")]
    public UserSummaryDto? User { get; set; }
}

public sealed class RegisterRequest
{
    [JsonPropertyName("username")]
    public string? Username { get; set; }

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;

    [JsonPropertyName("full_name")]
    public string FullName { get; set; } = string.Empty;

    [JsonPropertyName("phone")]
    public string? Phone { get; set; }

    [JsonPropertyName("cccd")]
    public string? Cccd { get; set; }

    [JsonPropertyName("role")]
    public string Role { get; set; } = "USER";
}

public sealed class RegisterResponse
{
    [JsonPropertyName("otp_required")]
    public bool OtpRequired { get; set; }

    [JsonPropertyName("user_id")]
    public long UserId { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("email_sent")]
    public bool EmailSent { get; set; }

    [JsonPropertyName("expires_in_seconds")]
    public int ExpiresInSeconds { get; set; } = 300;

    [JsonPropertyName("resend_after_seconds")]
    public int ResendAfterSeconds { get; set; } = 60;

    [JsonPropertyName("debug_otp")]
    public string? DebugOtp { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("access_token")]
    public string? AccessToken { get; set; }

    [JsonPropertyName("refresh_token")]
    public string? RefreshToken { get; set; }

    [JsonPropertyName("user")]
    public UserSummaryDto? User { get; set; }
}

public sealed class VerifyOtpResponse
{
    [JsonPropertyName("verified")]
    public bool Verified { get; set; }

    [JsonPropertyName("certificate_serial")]
    public string? CertificateSerial { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class ForgotPasswordRequest
{
    [JsonPropertyName("identifier")]
    public string Identifier { get; set; } = string.Empty;
}

public sealed class ForgotPasswordResponse
{
    [JsonPropertyName("otp_required")]
    public bool OtpRequired { get; set; }

    [JsonPropertyName("user_id")]
    public long UserId { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("email_sent")]
    public bool EmailSent { get; set; }

    [JsonPropertyName("expires_in_seconds")]
    public int ExpiresInSeconds { get; set; } = 300;

    [JsonPropertyName("resend_after_seconds")]
    public int ResendAfterSeconds { get; set; } = 60;

    [JsonPropertyName("debug_otp")]
    public string? DebugOtp { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class ResetPasswordRequest
{
    [JsonPropertyName("identifier")]
    public string Identifier { get; set; } = string.Empty;

    [JsonPropertyName("otp_code")]
    public string OtpCode { get; set; } = "000000";

    [JsonPropertyName("new_password")]
    public string NewPassword { get; set; } = string.Empty;
}
