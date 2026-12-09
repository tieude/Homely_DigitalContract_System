using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using Homely.Client.Shared.Api;

namespace Homely.Client.Shared.Profile;

/// <summary>Hồ sơ cá nhân đầy đủ (GET/PUT /api/profile/me) - dùng chung Admin &amp; User.</summary>
public sealed class ProfileDetailDto
{
    [JsonPropertyName("user_id")] public long UserId { get; set; }
    [JsonPropertyName("username")] public string? Username { get; set; }
    [JsonPropertyName("account_email")] public string? AccountEmail { get; set; }
    [JsonPropertyName("role")] public string? Role { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }

    [JsonPropertyName("full_name")] public string? FullName { get; set; }
    [JsonPropertyName("date_of_birth")] public string? DateOfBirth { get; set; }
    [JsonPropertyName("gender")] public string? Gender { get; set; }
    [JsonPropertyName("ethnicity")] public string? Ethnicity { get; set; }
    [JsonPropertyName("religion")] public string? Religion { get; set; }
    [JsonPropertyName("nationality")] public string? Nationality { get; set; }
    [JsonPropertyName("marital_status")] public string? MaritalStatus { get; set; }
    [JsonPropertyName("email")] public string? Email { get; set; }
    [JsonPropertyName("phone")] public string? Phone { get; set; }
    [JsonPropertyName("place_of_birth")] public string? PlaceOfBirth { get; set; }

    [JsonPropertyName("perm_country")] public string? PermCountry { get; set; }
    [JsonPropertyName("perm_province")] public string? PermProvince { get; set; }
    [JsonPropertyName("perm_ward")] public string? PermWard { get; set; }
    [JsonPropertyName("perm_street")] public string? PermStreet { get; set; }
    [JsonPropertyName("temp_address")] public string? TempAddress { get; set; }

    [JsonPropertyName("cccd")] public string? Cccd { get; set; }
    [JsonPropertyName("cccd_front_image")] public string? CccdFrontImage { get; set; }
    [JsonPropertyName("cccd_back_image")] public string? CccdBackImage { get; set; }
    [JsonPropertyName("driver_license_no")] public string? DriverLicenseNo { get; set; }
    [JsonPropertyName("driver_license_image")] public string? DriverLicenseImage { get; set; }
    [JsonPropertyName("license_plate")] public string? LicensePlate { get; set; }
    [JsonPropertyName("vehicle_plate_image")] public string? VehiclePlateImage { get; set; }

    [JsonPropertyName("bank_account_no")] public string? BankAccountNo { get; set; }
    [JsonPropertyName("bank_name")] public string? BankName { get; set; }
    [JsonPropertyName("bank_branch")] public string? BankBranch { get; set; }

    [JsonPropertyName("current_room")] public ProfileRoomDto? CurrentRoom { get; set; }

    public string? GetImagePath(string docType) => docType switch
    {
        ProfileDocTypes.CccdFront => CccdFrontImage,
        ProfileDocTypes.CccdBack => CccdBackImage,
        ProfileDocTypes.DriverLicense => DriverLicenseImage,
        ProfileDocTypes.VehiclePlate => VehiclePlateImage,
        _ => null
    };
}

public sealed class ProfileRoomDto
{
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string? RoomCode { get; set; }
    [JsonPropertyName("building_block")] public string? BuildingBlock { get; set; }
    [JsonPropertyName("floor_no")] public int? FloorNo { get; set; }
}

public sealed class ProfileImageUploadResponse
{
    [JsonPropertyName("doc_type")] public string? DocType { get; set; }
    [JsonPropertyName("url")] public string? Url { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
}

public sealed class OtpRequestResponse
{
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("email")] public string? Email { get; set; }
    [JsonPropertyName("email_masked")] public string? EmailMasked { get; set; }
    [JsonPropertyName("expires_in_seconds")] public int ExpiresInSeconds { get; set; }
    [JsonPropertyName("resend_after_seconds")] public int ResendAfterSeconds { get; set; }
    [JsonPropertyName("email_sent")] public bool EmailSent { get; set; }
    [JsonPropertyName("debug_otp")] public string? DebugOtp { get; set; }
}

public sealed class ChangePasswordResultDto
{
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
    [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
}

public static class ProfileDocTypes
{
    public const string CccdFront = "cccd_front";
    public const string CccdBack = "cccd_back";
    public const string DriverLicense = "driver_license";
    public const string VehiclePlate = "vehicle_plate";

    public static readonly string[] All = { CccdFront, CccdBack, DriverLicense, VehiclePlate };

    public static string DisplayName(string docType) => docType switch
    {
        CccdFront => "CCCD mặt trước",
        CccdBack => "CCCD mặt sau",
        DriverLicense => "Bằng lái (nếu có)",
        VehiclePlate => "Biển số xe",
        _ => docType
    };
}

/// <summary>API Hồ sơ cá nhân dùng chung cho ADMIN &amp; USER (JWT qua BaseApiClient).</summary>
public static class ProfileApi
{
    public static Task<ProfileDetailDto?> GetMyProfileAsync() =>
        BaseApiClient.GetAsync<ProfileDetailDto>("/api/profile/me");

    public static Task<ProfileDetailDto?> UpdateMyProfileAsync(object body) =>
        BaseApiClient.PutAsync<ProfileDetailDto>("/api/profile/me", body);

    public static Task<ProfileImageUploadResponse?> UploadImageAsync(string docType, string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);
        var fileName = Path.GetFileName(filePath);
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var mime = ext == ".png" ? "image/png" : "image/jpeg";
        return BaseApiClient.PostMultipartAsync<ProfileImageUploadResponse>("/api/profile/me/upload-image", () =>
        {
            var form = new MultipartFormDataContent();
            form.Add(new StringContent(docType), "doc_type");
            var fileContent = new ByteArrayContent(bytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(mime);
            form.Add(fileContent, "file", fileName);
            return form;
        });
    }

    public static async Task<Image?> DownloadImageAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var bytes = await BaseApiClient.GetBytesAsync(path);
        using var ms = new MemoryStream(bytes);
        using var raw = Image.FromStream(ms);
        return new Bitmap(raw);
    }

    public static Task<OtpRequestResponse?> RequestChangePasswordOtpAsync(string oldPassword) =>
        BaseApiClient.PostAsync<OtpRequestResponse>("/api/profile/change-password/request-otp", new { old_password = oldPassword });

    public static Task<ChangePasswordResultDto?> ConfirmChangePasswordAsync(string oldPassword, string newPassword, string otpCode) =>
        BaseApiClient.PostAsync<ChangePasswordResultDto>("/api/profile/change-password/confirm",
            new { old_password = oldPassword, new_password = newPassword, otp_code = otpCode });
}
