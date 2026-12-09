using System.Text.Json;
using Homely.Client.Admin.Dtos;
using Homely.Client.Shared.Api;
using Homely.Client.Shared.Dtos;

namespace Homely.Client.Admin.Api;

public static class AdminApi
{
    // Dashboard
    public static Task<AdminDashboardDto?> GetDashboardAsync() =>
        BaseApiClient.GetAsync<AdminDashboardDto>("/api/admin/dashboard");

    // Rooms
    public static Task<RoomStatsDto?> GetRoomStatsAsync() =>
        BaseApiClient.GetAsync<RoomStatsDto>("/api/rooms/stats");

    public static Task<RoomFiltersDto?> GetRoomFiltersAsync() =>
        BaseApiClient.GetAsync<RoomFiltersDto>("/api/rooms/filters");

    public static Task<PagedResult<RoomDto>?> ListRoomsAsync(
        string? buildingBlock = null,
        int? floorNo = null,
        string? status = null,
        string? q = null,
        int page = 1,
        int pageSize = 15)
    {
        var qs = $"?page={page}&page_size={pageSize}";
        if (!string.IsNullOrWhiteSpace(buildingBlock)) qs += $"&building_block={Uri.EscapeDataString(buildingBlock)}";
        if (floorNo.HasValue) qs += $"&floor_no={floorNo.Value}";
        if (!string.IsNullOrWhiteSpace(status)) qs += $"&status={Uri.EscapeDataString(status)}";
        if (!string.IsNullOrWhiteSpace(q)) qs += $"&q={Uri.EscapeDataString(q)}";
        return BaseApiClient.GetAsync<PagedResult<RoomDto>>($"/api/rooms{qs}");
    }

    public static Task<RoomDto?> CreateRoomAsync(object body) =>
        BaseApiClient.PostAsync<RoomDto>("/api/rooms", body);

    public static Task<RoomDto?> UpdateRoomAsync(long roomId, object body) =>
        BaseApiClient.PutAsync<RoomDto>($"/api/rooms/{roomId}", body);

    public static Task<MessageResponse?> UpdateRoomStatusAsync(long roomId, string status) =>
        BaseApiClient.PatchAsync<MessageResponse>($"/api/rooms/{roomId}/status", new { status });

    public static Task<RoomResidentsResponseDto?> GetRoomResidentsAsync(long roomId) =>
        BaseApiClient.GetAsync<RoomResidentsResponseDto>($"/api/rooms/{roomId}/residents");

    public static Task<MessageResponse?> DeleteRoomAsync(long roomId) =>
        BaseApiClient.DeleteAsync<MessageResponse>($"/api/rooms/{roomId}");

    // Users
    public static Task<AdminUserStatsDto?> GetUserStatsAsync() =>
        BaseApiClient.GetAsync<AdminUserStatsDto>("/api/admin/users/stats");

    public static Task<List<AdminRoomOptionDto>?> ListUserRoomsAsync() =>
        BaseApiClient.GetAsync<List<AdminRoomOptionDto>>("/api/admin/users/rooms");

    public static Task<AdminUserListResponse?> ListUsersAsync(
        long? roomId = null,
        string? status = null,
        bool includeDeleted = false,
        string? search = null,
        int page = 1,
        int pageSize = 15)
    {
        var qs = $"?page={page}&page_size={pageSize}&include_deleted={(includeDeleted ? "true" : "false")}";
        if (roomId.HasValue) qs += $"&room_id={roomId.Value}";
        if (!string.IsNullOrWhiteSpace(status)) qs += $"&status={Uri.EscapeDataString(status)}";
        if (!string.IsNullOrWhiteSpace(search)) qs += $"&search={Uri.EscapeDataString(search)}";
        return BaseApiClient.GetAsync<AdminUserListResponse>($"/api/admin/users{qs}");
    }

    public static Task<AdminUserDto?> CreateUserAsync(object body) =>
        BaseApiClient.PostAsync<AdminUserDto>("/api/admin/users", body);

    public static Task<AdminUserDto?> UpdateUserAsync(long userId, object body) =>
        BaseApiClient.PutAsync<AdminUserDto>($"/api/admin/users/{userId}", body);

    public static Task<MessageResponse?> AssignTestResidencyAsync(long userId, long? roomId = null) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/admin/users/{userId}/assign-test-residency", new { room_id = roomId });

    public static Task<MessageResponse?> ToggleLockUserAsync(long userId) =>
        BaseApiClient.PatchAsync<MessageResponse>($"/api/admin/users/{userId}/toggle-lock");

    public static Task<MessageResponse?> VerifyUserEmailAsync(long userId) =>
        BaseApiClient.PatchAsync<MessageResponse>($"/api/admin/users/{userId}/verify-email");

    public static Task<MessageResponse?> DeleteUserAsync(long userId) =>
        BaseApiClient.DeleteAsync<MessageResponse>($"/api/admin/users/{userId}");

    public static Task<MessageResponse?> RestoreUserAsync(long userId) =>
        BaseApiClient.PatchAsync<MessageResponse>($"/api/admin/users/{userId}/restore");

    public static Task<MessageResponse?> BulkActionUsersAsync(List<long> userIds, string action) =>
        BaseApiClient.PostAsync<MessageResponse>("/api/admin/users/bulk-action", new { user_ids = userIds, action });

    // Contracts
    public static Task<List<ContractDto>?> ListContractsAsync(string? status = null, string? search = null)
    {
        var qs = "?";
        if (!string.IsNullOrWhiteSpace(status)) qs += $"status={Uri.EscapeDataString(status)}&";
        if (!string.IsNullOrWhiteSpace(search)) qs += $"search={Uri.EscapeDataString(search)}";
        return BaseApiClient.GetAsync<List<ContractDto>>($"/api/contracts{qs.TrimEnd('?', '&')}");
    }

    public static Task<ContractDto?> CreateContractAsync(object body) =>
        BaseApiClient.PostAsync<ContractDto>("/api/contracts", body);

    public static Task<MessageResponse?> DeleteContractAsync(long contractId) =>
        BaseApiClient.DeleteAsync<MessageResponse>($"/api/contracts/{contractId}");

    public static Task<JsonElement> RequestContractOtpAsync(long contractId, string role) =>
        BaseApiClient.PostAsync<JsonElement>($"/api/contracts/{contractId}/request-otp?signer_role={role}");

    public static Task<MessageResponse?> AdminSignContractAsync(long contractId, string otp) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/admin-sign", new { otp });

    public static Task<MessageResponse?> RevokeContractAsync(long contractId) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/revoke");

    public static Task<JsonElement> VerifyContract1ClickAsync(long contractId) =>
        BaseApiClient.PostAsync<JsonElement>($"/api/contracts/{contractId}/verify-1click");

    public static Task<byte[]> ExportContractPdfAsync(long contractId) =>
        BaseApiClient.GetBytesAsync($"/api/contracts/{contractId}/export-pdf");

    // Billing & Payments
    public static Task<InvoiceOptionsResponse?> GetInvoiceOptionsAsync() =>
        BaseApiClient.GetAsync<InvoiceOptionsResponse>("/api/admin/invoices/options");

    public static Task<AdminInvoiceListResponse?> ListInvoicesAsync(
        string? q = null,
        string? status = null,
        string mode = "ALL",
        string? month = null,
        int page = 1,
        int pageSize = 15)
    {
        var qs = $"?page={page}&page_size={pageSize}&mode={Uri.EscapeDataString(mode)}";
        if (!string.IsNullOrWhiteSpace(q)) qs += $"&q={Uri.EscapeDataString(q)}";
        if (!string.IsNullOrWhiteSpace(status)) qs += $"&status={Uri.EscapeDataString(status)}";
        if (!string.IsNullOrWhiteSpace(month)) qs += $"&month={Uri.EscapeDataString(month)}";
        return BaseApiClient.GetAsync<AdminInvoiceListResponse>($"/api/admin/invoices{qs}");
    }

    public static Task<AdminInvoiceDetailDto?> GetInvoiceDetailAsync(long invoiceId) =>
        BaseApiClient.GetAsync<AdminInvoiceDetailDto>($"/api/admin/invoices/{invoiceId}");

    public static Task<JsonElement> CreateInvoiceAsync(object body) =>
        BaseApiClient.PostAsync<JsonElement>("/api/admin/invoices", body);

    public static Task<JsonElement> PeriodIssueInvoiceAsync(object body) =>
        BaseApiClient.PostAsync<JsonElement>("/api/admin/invoices/period-issue", body);

    public static Task<JsonElement> UpdateInvoiceAsync(long invoiceId, object body) =>
        BaseApiClient.PutAsync<JsonElement>($"/api/admin/invoices/{invoiceId}", body);

    public static Task<MessageResponse?> MarkInvoicePaidCashAsync(long invoiceId) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/admin/invoices/{invoiceId}/mark-paid-cash");

    public static Task<MessageResponse?> CancelInvoiceAsync(long invoiceId) =>
        BaseApiClient.PatchAsync<MessageResponse>($"/api/admin/invoices/{invoiceId}/cancel");

    public static Task<List<PricingConfigDto>?> ListPricingAsync() =>
        BaseApiClient.GetAsync<List<PricingConfigDto>>("/api/admin/pricing");

    public static Task<MessageResponse?> UpsertPricingAsync(object body) =>
        BaseApiClient.PostAsync<MessageResponse>("/api/admin/pricing", body);

    public static Task<ReconciliationResponseDto?> GetReconciliationAsync() =>
        BaseApiClient.GetAsync<ReconciliationResponseDto>("/api/admin/reconciliation");

    public static Task<ItemsWrapper<RoomDebtDto>?> GetDebtsByRoomAsync() =>
        BaseApiClient.GetAsync<ItemsWrapper<RoomDebtDto>>("/api/admin/debts/by-room");

    public static Task<ItemsWrapper<PaymentAttemptDto>?> ListPaymentAttemptsAsync() =>
        BaseApiClient.GetAsync<ItemsWrapper<PaymentAttemptDto>>("/api/admin/payment-attempts");

    public static Task<ItemsWrapper<SepayTransactionDto>?> ListSepayTransactionsAsync() =>
        BaseApiClient.GetAsync<ItemsWrapper<SepayTransactionDto>>("/api/admin/sepay-transactions");

    // Services
    public static Task<ServiceStatsDto?> GetServiceStatsAsync() =>
        BaseApiClient.GetAsync<ServiceStatsDto>("/api/admin/services/stats");

    public static Task<List<ServiceDto>?> ListServicesAsync(string? type = null, string? keyword = null)
    {
        var qs = "?";
        if (!string.IsNullOrWhiteSpace(type)) qs += $"type={Uri.EscapeDataString(type)}&";
        if (!string.IsNullOrWhiteSpace(keyword)) qs += $"keyword={Uri.EscapeDataString(keyword)}";
        return BaseApiClient.GetAsync<List<ServiceDto>>($"/api/admin/services{qs.TrimEnd('?', '&')}");
    }

    public static Task<ServicePagedResponseDto?> ListServicesPagedAsync(
        string? type = null, string? status = null, string? keyword = null, int page = 1, int pageSize = 10)
    {
        var qs = $"?page={page}&page_size={pageSize}";
        if (!string.IsNullOrWhiteSpace(type) && type != "ALL") qs += $"&type={Uri.EscapeDataString(type)}";
        if (!string.IsNullOrWhiteSpace(status) && status != "ALL") qs += $"&status={Uri.EscapeDataString(status)}";
        if (!string.IsNullOrWhiteSpace(keyword)) qs += $"&keyword={Uri.EscapeDataString(keyword.Trim())}";
        return BaseApiClient.GetAsync<ServicePagedResponseDto>($"/api/admin/services{qs}");
    }

    public static Task<JsonElement> CreateServiceAsync(object body) =>
        BaseApiClient.PostAsync<JsonElement>("/api/admin/services", body);

    public static Task<JsonElement> UpdateServiceAsync(long serviceId, object body) =>
        BaseApiClient.PutAsync<JsonElement>($"/api/admin/services/{serviceId}", body);

    public static Task<MessageResponse?> ToggleServiceStatusAsync(long serviceId) =>
        BaseApiClient.PatchAsync<MessageResponse>($"/api/admin/services/{serviceId}/toggle-status");

    public static Task<MessageResponse?> DeleteServiceAsync(long serviceId) =>
        BaseApiClient.DeleteAsync<MessageResponse>($"/api/admin/services/{serviceId}");

    public static Task<List<ServiceSubscriberDto>?> ListServiceSubscribersAsync(long serviceId) =>
        BaseApiClient.GetAsync<List<ServiceSubscriberDto>>($"/api/admin/services/{serviceId}/subscribers");

    public static Task<List<AdminServiceSubscriptionDto>?> ListAllServiceSubscriptionsAsync(string? status = null, long? serviceId = null)
    {
        var qs = "?";
        if (!string.IsNullOrWhiteSpace(status) && status != "ALL") qs += $"status={Uri.EscapeDataString(status)}&";
        if (serviceId.HasValue && serviceId.Value > 0) qs += $"service_id={serviceId.Value}";
        return BaseApiClient.GetAsync<List<AdminServiceSubscriptionDto>>($"/api/admin/services/subscriptions{qs.TrimEnd('?', '&')}");
    }

    public static Task<MessageResponse?> ApproveServiceSubscriptionAsync(long subscriptionId) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/admin/services/subscriptions/{subscriptionId}/approve");

    public static Task<MessageResponse?> RejectServiceSubscriptionAsync(long subscriptionId, string reason) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/admin/services/subscriptions/{subscriptionId}/reject", new { reason });

    public static Task<MessageResponse?> AssignRoomServiceAsync(long roomId, long serviceId, int quantity, string action) =>
        BaseApiClient.PostAsync<MessageResponse>("/api/admin/services/subscriptions/assign", new { room_id = roomId, service_id = serviceId, quantity, action });

    public static Task<MeterReadingsResponseDto?> ListMeterReadingsAsync(long? roomId = null, long? serviceId = null, long? cycleId = null)
    {
        var qs = "?";
        if (roomId.HasValue && roomId.Value > 0) qs += $"room_id={roomId.Value}&";
        if (serviceId.HasValue && serviceId.Value > 0) qs += $"service_id={serviceId.Value}&";
        if (cycleId.HasValue && cycleId.Value > 0) qs += $"billing_cycle_id={cycleId.Value}";
        return BaseApiClient.GetAsync<MeterReadingsResponseDto>($"/api/admin/services/meter-readings{qs.TrimEnd('?', '&')}");
    }

    public static Task<MessageResponse?> RecordMeterReadingAsync(object body) =>
        BaseApiClient.PostAsync<MessageResponse>("/api/admin/services/meter-readings", body);

    // Notifications
    public static Task<NotificationStatsDto?> GetNotificationStatsAsync() =>
        BaseApiClient.GetAsync<NotificationStatsDto>("/api/admin/notifications/stats");

    public static Task<List<NotificationTargetBlockDto>?> ListNotificationTargetBlocksAsync() =>
        BaseApiClient.GetAsync<List<NotificationTargetBlockDto>>("/api/admin/notifications/targets/blocks");

    public static Task<List<NotificationTargetRoomDto>?> ListNotificationTargetRoomsAsync() =>
        BaseApiClient.GetAsync<List<NotificationTargetRoomDto>>("/api/admin/notifications/targets/rooms");

    public static Task<AdminNotificationListResponse?> ListNotificationsAsync(
        string? category = null, string? targetType = null, string? status = null, string? q = null, int page = 1, int pageSize = 8)
    {
        var qs = $"?page={page}&page_size={pageSize}";
        if (!string.IsNullOrWhiteSpace(category)) qs += $"&category={Uri.EscapeDataString(category)}";
        if (!string.IsNullOrWhiteSpace(targetType)) qs += $"&target_type={Uri.EscapeDataString(targetType)}";
        if (!string.IsNullOrWhiteSpace(status)) qs += $"&status={Uri.EscapeDataString(status)}";
        if (!string.IsNullOrWhiteSpace(q)) qs += $"&q={Uri.EscapeDataString(q)}";
        return BaseApiClient.GetAsync<AdminNotificationListResponse>($"/api/admin/notifications{qs}");
    }

    public static Task<JsonElement> CreateNotificationAsync(object body) =>
        BaseApiClient.PostAsync<JsonElement>("/api/admin/notifications", body);

    public static Task<JsonElement> UpdateNotificationAsync(long notificationId, object body) =>
        BaseApiClient.PutAsync<JsonElement>($"/api/admin/notifications/{notificationId}", body);

    public static Task<MessageResponse?> SendNotificationAsync(long notificationId, string targetType = "Toàn bộ", List<string>? targetList = null) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/admin/notifications/{notificationId}/send", new { target_type = targetType, target_list = targetList ?? new List<string>() });

    public static Task<MessageResponse?> DeleteNotificationAsync(long notificationId) =>
        BaseApiClient.DeleteAsync<MessageResponse>($"/api/admin/notifications/{notificationId}");

    // Resident Feedbacks
    public static Task<AdminFeedbackListResponse?> ListFeedbacksAsync(string? status = null, string? q = null, int page = 1, int pageSize = 8)
    {
        var qs = $"?page={page}&page_size={pageSize}";
        if (!string.IsNullOrWhiteSpace(status)) qs += $"&status={Uri.EscapeDataString(status)}";
        if (!string.IsNullOrWhiteSpace(q)) qs += $"&q={Uri.EscapeDataString(q)}";
        return BaseApiClient.GetAsync<AdminFeedbackListResponse>($"/api/admin/feedbacks{qs}");
    }

    public static Task<MessageResponse?> RespondFeedbackAsync(long feedbackId, string status, string? adminReply) =>
        BaseApiClient.PatchAsync<MessageResponse>($"/api/admin/feedbacks/{feedbackId}/respond", new { status, admin_reply = adminReply });

    // Profile
    public static Task<ProfileDto?> GetProfileAsync() =>
        BaseApiClient.GetAsync<ProfileDto>("/api/profile");

    public static Task<ProfileDto?> UpdateProfileAsync(object body) =>
        BaseApiClient.PutAsync<ProfileDto>("/api/profile", body);

    public static Task<JsonElement> ChangePasswordAsync(string currentPassword, string newPassword) =>
        BaseApiClient.PostAsync<JsonElement>("/api/profile/change-password", new { current_password = currentPassword, new_password = newPassword });

    public static Task<ItemsWrapper<SessionDto>?> ListSessionsAsync() =>
        BaseApiClient.GetAsync<ItemsWrapper<SessionDto>>("/api/profile/sessions");

    public static Task<MessageResponse?> RevokeSessionAsync(long tokenId) =>
        BaseApiClient.DeleteAsync<MessageResponse>($"/api/profile/sessions/{tokenId}");

    // Paid History (Admin)
    public static Task<Homely.Client.User.Dtos.PaidHistoryListResponse?> ListAdminPaidHistoryAsync(
        string? buildingBlock = null,
        string? roomCode = null,
        string? category = null,
        string? fromDate = null,
        string? toDate = null)
    {
        var qs = "?";
        if (!string.IsNullOrWhiteSpace(buildingBlock) && buildingBlock != "ALL") qs += $"building_block={Uri.EscapeDataString(buildingBlock)}&";
        if (!string.IsNullOrWhiteSpace(roomCode)) qs += $"room_code={Uri.EscapeDataString(roomCode.Trim())}&";
        if (!string.IsNullOrWhiteSpace(category) && category != "Tất cả") qs += $"category={Uri.EscapeDataString(category)}&";
        if (!string.IsNullOrWhiteSpace(fromDate)) qs += $"from_date={Uri.EscapeDataString(fromDate)}&";
        if (!string.IsNullOrWhiteSpace(toDate)) qs += $"to_date={Uri.EscapeDataString(toDate)}";
        return BaseApiClient.GetAsync<Homely.Client.User.Dtos.PaidHistoryListResponse>($"/api/admin/paid-history{qs.TrimEnd('?', '&')}");
    }
}
