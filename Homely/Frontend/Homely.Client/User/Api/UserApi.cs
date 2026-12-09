using System.Text.Json;
using Homely.Client.Shared.Api;
using Homely.Client.Shared.Dtos;
using Homely.Client.User.Dtos;

namespace Homely.Client.User.Api;

public static class UserApi
{
    public static Task<UserDashboardDto?> GetDashboardAsync() =>
        BaseApiClient.GetAsync<UserDashboardDto>("/api/user/dashboard");

    public static Task<MyRoomResponseDto?> GetMyRoomAsync() =>
        BaseApiClient.GetAsync<MyRoomResponseDto>("/api/rooms/me");

    public static Task<AvailableRoomListResponse?> ListAvailableRoomsAsync(
        string? buildingBlock = null,
        string? q = null,
        int page = 1,
        int pageSize = 50)
    {
        var qs = $"?page={page}&page_size={pageSize}";
        if (!string.IsNullOrWhiteSpace(buildingBlock) && buildingBlock != "ALL")
            qs += $"&building_block={Uri.EscapeDataString(buildingBlock)}";
        if (!string.IsNullOrWhiteSpace(q))
            qs += $"&q={Uri.EscapeDataString(q.Trim())}";
        return BaseApiClient.GetAsync<AvailableRoomListResponse>($"/api/rooms{qs}");
    }

    public static Task<MessageResponse?> RegisterRoomAsync(long roomId, int leaseMonths = 6, string? moveInDate = null) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/rooms/{roomId}/register", new { lease_months = leaseMonths, move_in_date = moveInDate });

    public static Task<List<UserContractDto>?> ListMyContractsAsync() =>
        BaseApiClient.GetAsync<List<UserContractDto>>("/api/contracts");

    public static Task<JsonElement> RequestSignOtpAsync(long contractId) =>
        BaseApiClient.PostAsync<JsonElement>($"/api/contracts/{contractId}/request-otp?signer_role=Resident");

    public static Task<MessageResponse?> UserSignContractAsync(long contractId, string otp) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/user-sign", new { otp });

    public static Task<MessageResponse?> UserRejectContractAsync(long contractId, string reason) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/user-reject", new { reason });

    public static Task<byte[]> ExportContractPdfAsync(long contractId) =>
        BaseApiClient.GetBytesAsync($"/api/contracts/{contractId}/export-pdf");

    public static Task<UserInvoiceListResponse?> ListMyInvoicesAsync(
        string? status = null,
        string? month = null,
        string? q = null,
        int page = 1,
        int pageSize = 15)
    {
        var qs = $"?page={page}&page_size={pageSize}";
        if (!string.IsNullOrWhiteSpace(status)) qs += $"&status={Uri.EscapeDataString(status)}";
        if (!string.IsNullOrWhiteSpace(month)) qs += $"&month={Uri.EscapeDataString(month)}";
        if (!string.IsNullOrWhiteSpace(q)) qs += $"&q={Uri.EscapeDataString(q)}";
        return BaseApiClient.GetAsync<UserInvoiceListResponse>($"/api/user/invoices{qs}");
    }

    public static Task<UserInvoiceDetailDto?> GetMyInvoiceDetailAsync(long invoiceId) =>
        BaseApiClient.GetAsync<UserInvoiceDetailDto>($"/api/user/invoices/{invoiceId}");

    public static Task<PaymentStartResponseDto?> StartVietQrPaymentAsync(long invoiceId, decimal? amount = null) =>
        BaseApiClient.PostAsync<PaymentStartResponseDto>("/api/payments/create-qr", new { invoice_id = invoiceId, method = "VIETQR", amount });

    public static Task<PaymentStatusDto?> GetPaymentStatusByCodeAsync(string paymentCode) =>
        BaseApiClient.GetAsync<PaymentStatusDto>($"/api/payments/status/{Uri.EscapeDataString(paymentCode)}");

    public static Task<UserListWrapper<UserPaymentHistoryDto>?> ListPaymentHistoryAsync() =>
        BaseApiClient.GetAsync<UserListWrapper<UserPaymentHistoryDto>>("/api/payments/history");

    public static async Task<byte[]> DownloadQrPngAsync(string qrUrl)
    {
        var bytes = await BaseApiClient.GetBytesAsync(qrUrl);
        if (bytes.Length < 8 || (bytes[0] == '<' && (System.Text.Encoding.ASCII.GetString(bytes, 0, Math.Min(64, bytes.Length)).Contains("<html", StringComparison.OrdinalIgnoreCase) || System.Text.Encoding.ASCII.GetString(bytes, 0, Math.Min(64, bytes.Length)).Contains("<svg", StringComparison.OrdinalIgnoreCase))))
            throw new InvalidOperationException("Dữ liệu tải về không phải ảnh PNG VietQR hợp lệ.");
        return bytes;
    }

    public static Task<UserServiceStatsDto?> GetServiceStatsAsync() =>
        BaseApiClient.GetAsync<UserServiceStatsDto>("/api/user/services/stats");

    public static Task<UserAvailableServicesResponse?> ListAvailableServicesAsync() =>
        BaseApiClient.GetAsync<UserAvailableServicesResponse>("/api/user/services/available");

    public static Task<List<UserSubscriptionDto>?> ListMySubscriptionsAsync(string? status = null, string? keyword = null)
    {
        var qs = "?";
        if (!string.IsNullOrWhiteSpace(status) && status != "ALL") qs += $"status={Uri.EscapeDataString(status)}&";
        if (!string.IsNullOrWhiteSpace(keyword)) qs += $"keyword={Uri.EscapeDataString(keyword.Trim())}";
        return BaseApiClient.GetAsync<List<UserSubscriptionDto>>($"/api/user/services/subscriptions{qs.TrimEnd('?', '&')}");
    }

    public static Task<JsonElement> SubscribeServiceAsync(long serviceId, int quantity, int duration, string? licensePlate, string? startAt = null) =>
        BaseApiClient.PostAsync<JsonElement>("/api/user/services/subscriptions", new
        {
            service_id = serviceId,
            quantity,
            duration,
            license_plate = licensePlate,
            start_at = startAt
        });

    public static Task<MessageResponse?> RenewSubscriptionAsync(long subscriptionId, string? startAt = null, int duration = 1) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/user/services/subscriptions/{subscriptionId}/renew", new
        {
            start_at = startAt,
            duration
        });

    public static Task<PaidHistoryListResponse?> ListMyPaidHistoryAsync(string? category = null, string? fromDate = null, string? toDate = null)
    {
        var qs = "?";
        if (!string.IsNullOrWhiteSpace(category) && category != "Tất cả") qs += $"category={Uri.EscapeDataString(category)}&";
        if (!string.IsNullOrWhiteSpace(fromDate)) qs += $"from_date={Uri.EscapeDataString(fromDate)}&";
        if (!string.IsNullOrWhiteSpace(toDate)) qs += $"to_date={Uri.EscapeDataString(toDate)}";
        return BaseApiClient.GetAsync<PaidHistoryListResponse>($"/api/user/paid-history{qs.TrimEnd('?', '&')}");
    }

    public static Task<MessageResponse?> CancelSubscriptionAsync(long subscriptionId) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/user/services/subscriptions/{subscriptionId}/cancel");

    public static Task<List<UserMeterReadingDto>?> ListMyMeterReadingsAsync() =>
        BaseApiClient.GetAsync<List<UserMeterReadingDto>>("/api/user/services/meter-readings");

    public static Task<UserNotificationStatsDto?> GetNotificationStatsAsync() =>
        BaseApiClient.GetAsync<UserNotificationStatsDto>("/api/user/notifications/stats");

    public static Task<UserNotificationListResponse?> ListNotificationsAsync(
        string? category = null, bool? isRead = null, string? q = null, int page = 1, int pageSize = 8)
    {
        var qs = $"?page={page}&page_size={pageSize}&";
        if (!string.IsNullOrWhiteSpace(category)) qs += $"category={Uri.EscapeDataString(category)}&";
        if (isRead.HasValue) qs += $"is_read={(isRead.Value ? "true" : "false")}&";
        if (!string.IsNullOrWhiteSpace(q)) qs += $"q={Uri.EscapeDataString(q)}";
        return BaseApiClient.GetAsync<UserNotificationListResponse>($"/api/user/notifications{qs.TrimEnd('?', '&')}");
    }

    public static Task<UserNotificationDto?> GetNotificationDetailAsync(long notificationId) =>
        BaseApiClient.GetAsync<UserNotificationDto>($"/api/user/notifications/{notificationId}?mark_read=true");

    public static Task<UserNotificationDto?> MarkNotificationReadAsync(long notificationId) =>
        BaseApiClient.PatchAsync<UserNotificationDto>($"/api/user/notifications/{notificationId}/read");

    public static Task<MessageResponse?> MarkAllNotificationsReadAsync() =>
        BaseApiClient.PostAsync<MessageResponse>("/api/user/notifications/mark-all-read");

    public static Task<JsonElement> SendFeedbackAsync(
        string title, string description, string roomCode,
        long? notificationId = null, string? imageName = null, string? imageBase64 = null) =>
        BaseApiClient.PostAsync<JsonElement>("/api/user/feedbacks", new
        {
            notification_id = notificationId,
            title,
            description,
            room_code = roomCode,
            image_name = imageName,
            image_base64 = imageBase64,
        });

    public static Task<List<UserFeedbackDto>?> ListMyFeedbacksAsync() =>
        BaseApiClient.GetAsync<List<UserFeedbackDto>>("/api/user/feedbacks");

    public static Task<UserProfileDto?> GetProfileAsync() =>
        BaseApiClient.GetAsync<UserProfileDto>("/api/profile");

    public static Task<UserProfileDto?> UpdateProfileAsync(object body) =>
        BaseApiClient.PutAsync<UserProfileDto>("/api/profile", body);

    public static Task<JsonElement> ChangePasswordAsync(string currentPassword, string newPassword) =>
        BaseApiClient.PostAsync<JsonElement>("/api/profile/change-password", new { current_password = currentPassword, new_password = newPassword });
}
