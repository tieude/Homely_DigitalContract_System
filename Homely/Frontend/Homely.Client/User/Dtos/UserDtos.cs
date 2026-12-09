using System.Text.Json.Serialization;

namespace Homely.Client.User.Dtos;

public sealed class UserDashboardDto
{
    [JsonPropertyName("room")] public UserRoomBriefDto? Room { get; set; }
    [JsonPropertyName("unpaid_invoices")] public long UnpaidInvoices { get; set; }
    [JsonPropertyName("unpaid_total")] public decimal UnpaidTotal { get; set; }
    [JsonPropertyName("unread_notifications")] public long UnreadNotifications { get; set; }
    [JsonPropertyName("recent_invoices")] public List<UserInvoiceBriefDto> RecentInvoices { get; set; } = new();
    [JsonPropertyName("recent_notifications")] public List<UserNotificationBriefDto> RecentNotifications { get; set; } = new();
}

public sealed class UserRoomBriefDto
{
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("building_block")] public string BuildingBlock { get; set; } = string.Empty;
    [JsonPropertyName("floor_no")] public int FloorNo { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("move_in_date")] public string? MoveInDate { get; set; }
}

public sealed class UserInvoiceBriefDto
{
    [JsonPropertyName("invoice_id")] public long InvoiceId { get; set; }
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("billing_month")] public string BillingMonth { get; set; } = string.Empty;
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("due_date")] public string DueDate { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class UserNotificationBriefDto
{
    [JsonPropertyName("notification_id")] public long NotificationId { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("category")] public string Category { get; set; } = string.Empty;
    [JsonPropertyName("event_date")] public string EventDate { get; set; } = string.Empty;
    [JsonPropertyName("is_read")] public bool IsRead { get; set; }
}

public sealed class MyRoomResponseDto
{
    [JsonPropertyName("has_room")] public bool HasRoom { get; set; }
    [JsonPropertyName("has_active_or_pending_contract")] public bool HasActiveOrPendingContract { get; set; }
    [JsonPropertyName("active_contract_code")] public string? ActiveContractCode { get; set; }
    [JsonPropertyName("room")] public MyRoomDetailDto? Room { get; set; }
    [JsonPropertyName("members")] public List<RoomMemberDto> Members { get; set; } = new();
    [JsonPropertyName("recent_invoices")] public List<UserInvoiceBriefDto> RecentInvoices { get; set; } = new();
    [JsonPropertyName("contracts")] public List<UserContractDto> Contracts { get; set; } = new();
}

public sealed class MyRoomDetailDto
{
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("room_name")] public string? RoomName { get; set; }
    [JsonPropertyName("building_block")] public string BuildingBlock { get; set; } = string.Empty;
    [JsonPropertyName("floor_no")] public int FloorNo { get; set; }
    [JsonPropertyName("area_m2")] public decimal AreaM2 { get; set; }
    [JsonPropertyName("rent_price")] public decimal RentPrice { get; set; }
    [JsonPropertyName("deposit_amount")] public decimal DepositAmount { get; set; }
    [JsonPropertyName("max_occupants")] public int MaxOccupants { get; set; }
    [JsonPropertyName("current_occupants")] public int CurrentOccupants { get; set; }
    [JsonPropertyName("lease_months")] public int LeaseMonths { get; set; }
    [JsonPropertyName("move_in_date")] public string? MoveInDate { get; set; }
    [JsonPropertyName("amenities")] public string? Amenities { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
}

public sealed class AvailableRoomDto
{
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("room_name")] public string? RoomName { get; set; }
    [JsonPropertyName("building_block")] public string BuildingBlock { get; set; } = string.Empty;
    [JsonPropertyName("floor_no")] public int FloorNo { get; set; }
    [JsonPropertyName("area_m2")] public decimal AreaM2 { get; set; }
    [JsonPropertyName("rent_price")] public decimal RentPrice { get; set; }
    [JsonPropertyName("deposit_amount")] public decimal DepositAmount { get; set; }
    [JsonPropertyName("max_occupants")] public int MaxOccupants { get; set; }
    [JsonPropertyName("current_occupants")] public int CurrentOccupants { get; set; }
    [JsonPropertyName("amenities")] public string? Amenities { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class AvailableRoomListResponse
{
    [JsonPropertyName("items")] public List<AvailableRoomDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("page")] public int Page { get; set; }
    [JsonPropertyName("page_size")] public int PageSize { get; set; }
}

public sealed class RoomMemberDto
{
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("cccd_masked")] public string? CccdMasked { get; set; }
    [JsonPropertyName("relationship")] public string? Relationship { get; set; }
}

public sealed class UserContractDto
{
    [JsonPropertyName("contract_id")] public long ContractId { get; set; }
    [JsonPropertyName("contract_code")] public string ContractCode { get; set; } = string.Empty;
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("start_date")] public string StartDate { get; set; } = string.Empty;
    [JsonPropertyName("end_date")] public string EndDate { get; set; } = string.Empty;
    [JsonPropertyName("monthly_price")] public decimal MonthlyPrice { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class UserInvoiceDto
{
    [JsonPropertyName("invoice_id")] public long InvoiceId { get; set; }
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("billing_month")] public string BillingMonth { get; set; } = string.Empty;
    [JsonPropertyName("billing_period")] public string? BillingPeriod { get; set; }
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("paid_amount")] public decimal PaidAmount { get; set; }
    [JsonPropertyName("remaining_amount")] public decimal RemainingAmount { get; set; }
    [JsonPropertyName("due_date")] public string DueDate { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("note")] public string? Note { get; set; }
}

public sealed class PaymentStartResponseDto
{
    [JsonPropertyName("payment_id")] public long PaymentId { get; set; }
    [JsonPropertyName("payment_code")] public string PaymentCode { get; set; } = string.Empty;
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("billing_period")] public string BillingPeriod { get; set; } = string.Empty;
    [JsonPropertyName("due_date")] public string DueDate { get; set; } = string.Empty;
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("paid_amount")] public decimal PaidAmount { get; set; }
    [JsonPropertyName("remaining_amount")] public decimal RemainingAmount { get; set; }
    [JsonPropertyName("amount")] public string Amount { get; set; } = "0";
    [JsonPropertyName("qr_url")] public string QrUrl { get; set; } = string.Empty;
    [JsonPropertyName("bank_id")] public string BankId { get; set; } = string.Empty;
    [JsonPropertyName("bank_account_no")] public string BankAccountNo { get; set; } = string.Empty;
    [JsonPropertyName("bank_account_name")] public string BankAccountName { get; set; } = string.Empty;
}

public sealed class PaymentStatusDto
{
    [JsonPropertyName("payment_id")] public long PaymentId { get; set; }
    [JsonPropertyName("payment_code")] public string PaymentCode { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("invoice_status")] public string? InvoiceStatus { get; set; }
    [JsonPropertyName("invoice_remaining_amount")] public decimal InvoiceRemainingAmount { get; set; }
}

public sealed class UserPaymentHistoryDto
{
    [JsonPropertyName("reference")] public string Reference { get; set; } = string.Empty;
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("provider")] public string Provider { get; set; } = string.Empty;
    [JsonPropertyName("expected_amount")] public decimal ExpectedAmount { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = string.Empty;
    [JsonPropertyName("paid_at")] public string? PaidAt { get; set; }
}

public sealed class UserServiceStatsDto
{
    [JsonPropertyName("has_active_contract")] public bool HasActiveContract { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("total_subscriptions")] public int TotalSubscriptions { get; set; }
    [JsonPropertyName("active_count")] public int ActiveCount { get; set; }
    [JsonPropertyName("pending_count")] public int PendingCount { get; set; }
    [JsonPropertyName("monthly_cost")] public decimal MonthlyCost { get; set; }
    [JsonPropertyName("expiring_count")] public int ExpiringCount { get; set; }
    [JsonPropertyName("active_summary")] public string ActiveSummary { get; set; } = string.Empty;
    [JsonPropertyName("pending_summary")] public string PendingSummary { get; set; } = string.Empty;
    [JsonPropertyName("expiring_summary")] public string ExpiringSummary { get; set; } = string.Empty;
}

public sealed class UserAvailableServicesResponse
{
    [JsonPropertyName("has_active_contract")] public bool HasActiveContract { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("items")] public List<UserAvailableServiceDto> Items { get; set; } = new();
}

public sealed class UserAvailableServiceDto
{
    [JsonPropertyName("service_id")] public long ServiceId { get; set; }
    [JsonPropertyName("service_code")] public string ServiceCode { get; set; } = string.Empty;
    [JsonPropertyName("service_name")] public string ServiceName { get; set; } = string.Empty;
    [JsonPropertyName("category")] public string Category { get; set; } = string.Empty;
    [JsonPropertyName("service_type")] public string ServiceType { get; set; } = "Option";
    [JsonPropertyName("billing_unit")] public string BillingUnit { get; set; } = "Tháng";
    [JsonPropertyName("requires_vehicle_plate")] public bool RequiresVehiclePlate { get; set; }
    [JsonPropertyName("unit")] public string Unit { get; set; } = string.Empty;
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("is_metered")] public bool IsMetered { get; set; }
    [JsonPropertyName("requires_subscription")] public bool RequiresSubscription { get; set; } = true;
    [JsonPropertyName("cho_phep_chon_so_luong")] public bool ChoPhepChonSoLuong { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "ACTIVE";
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
    [JsonPropertyName("available_slots")] public int AvailableSlots { get; set; }
    [JsonPropertyName("is_subscribed")] public int IsSubscribed { get; set; }
}

public sealed class UserSubscriptionDto
{
    [JsonPropertyName("subscription_id")] public long SubscriptionId { get; set; }
    [JsonPropertyName("service_id")] public long ServiceId { get; set; }
    [JsonPropertyName("service_code")] public string ServiceCode { get; set; } = string.Empty;
    [JsonPropertyName("service_name")] public string ServiceName { get; set; } = string.Empty;
    [JsonPropertyName("category")] public string Category { get; set; } = string.Empty;
    [JsonPropertyName("service_type")] public string ServiceType { get; set; } = "Option";
    [JsonPropertyName("billing_unit")] public string BillingUnit { get; set; } = "Tháng";
    [JsonPropertyName("requires_vehicle_plate")] public bool RequiresVehiclePlate { get; set; }
    [JsonPropertyName("unit")] public string Unit { get; set; } = string.Empty;
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
    [JsonPropertyName("quantity")] public int Quantity { get; set; }
    [JsonPropertyName("duration_value")] public int DurationValue { get; set; } = 1;
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("invoice_code")] public string? InvoiceCode { get; set; }
    [JsonPropertyName("invoice_status")] public string? InvoiceStatus { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("start_date")] public string StartDate { get; set; } = string.Empty;
    [JsonPropertyName("end_date")] public string? EndDate { get; set; }
    [JsonPropertyName("start_at")] public string? StartAt { get; set; }
    [JsonPropertyName("end_at")] public string? EndAt { get; set; }
    [JsonPropertyName("renew_count")] public int RenewCount { get; set; }
    [JsonPropertyName("reject_reason")] public string? RejectReason { get; set; }
    [JsonPropertyName("license_plate")] public string? LicensePlate { get; set; }
    [JsonPropertyName("is_fixed")] public bool IsFixed { get; set; }
    [JsonPropertyName("can_cancel")] public bool CanCancel { get; set; }
}

public sealed class PaidHistoryItemDto
{
    [JsonPropertyName("invoice_id")] public long InvoiceId { get; set; }
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("transaction_ref")] public string TransactionRef { get; set; } = string.Empty;
    [JsonPropertyName("paid_at")] public string? PaidAt { get; set; }
    [JsonPropertyName("service_name")] public string ServiceName { get; set; } = string.Empty;
    [JsonPropertyName("category_label")] public string CategoryLabel { get; set; } = string.Empty;
    [JsonPropertyName("building_block")] public string BuildingBlock { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("resident_name")] public string ResidentName { get; set; } = string.Empty;
    [JsonPropertyName("total_paid")] public decimal TotalPaid { get; set; }
    [JsonPropertyName("period_label")] public string? PeriodLabel { get; set; }
    [JsonPropertyName("previous_index")] public decimal? PreviousIndex { get; set; }
    [JsonPropertyName("current_index")] public decimal? CurrentIndex { get; set; }
    [JsonPropertyName("usage_amount")] public decimal? UsageAmount { get; set; }
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
    [JsonPropertyName("unit")] public string? Unit { get; set; }
    [JsonPropertyName("start_at")] public string? StartAt { get; set; }
    [JsonPropertyName("end_at")] public string? EndAt { get; set; }
    [JsonPropertyName("duration_label")] public string? DurationLabel { get; set; }
    [JsonPropertyName("license_plate")] public string? LicensePlate { get; set; }
}

public sealed class PaidHistoryListResponse
{
    [JsonPropertyName("items")] public List<PaidHistoryItemDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public int Total { get; set; }
}

public sealed class UserMeterReadingDto
{
    [JsonPropertyName("reading_id")] public long ReadingId { get; set; }
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("service_code")] public string ServiceCode { get; set; } = string.Empty;
    [JsonPropertyName("service_name")] public string ServiceName { get; set; } = string.Empty;
    [JsonPropertyName("unit")] public string Unit { get; set; } = string.Empty;
    [JsonPropertyName("period_label")] public string PeriodLabel { get; set; } = string.Empty;
    [JsonPropertyName("previous_index")] public decimal PreviousIndex { get; set; }
    [JsonPropertyName("current_index")] public decimal CurrentIndex { get; set; }
    [JsonPropertyName("usage_amount")] public decimal UsageAmount { get; set; }
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }
}

public sealed class UserNotificationDto
{
    [JsonPropertyName("notification_id")] public long NotificationId { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
    [JsonPropertyName("category")] public string Category { get; set; } = string.Empty;
    [JsonPropertyName("event_date")] public string EventDate { get; set; } = string.Empty;
    [JsonPropertyName("target_type")] public string TargetType { get; set; } = string.Empty;
    [JsonPropertyName("target_list")] public string? TargetList { get; set; }
    [JsonPropertyName("sender_name")] public string? SenderName { get; set; }
    [JsonPropertyName("sent_at")] public string? SentAt { get; set; }
    [JsonPropertyName("is_read")] public bool IsRead { get; set; }
}

public sealed class UserProfileDto
{
    [JsonPropertyName("user_id")] public long UserId { get; set; }
    [JsonPropertyName("email")] public string? Email { get; set; }
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("phone")] public string? Phone { get; set; }
    [JsonPropertyName("cccd_masked")] public string? CccdMasked { get; set; }
    [JsonPropertyName("address")] public string? Address { get; set; }
}

public sealed class UserInvoiceStatsDto
{
    [JsonPropertyName("unpaid")] public decimal Unpaid { get; set; }
    [JsonPropertyName("paid")] public decimal Paid { get; set; }
    [JsonPropertyName("outstanding")] public decimal Outstanding { get; set; }
    [JsonPropertyName("nearest_due")] public string? NearestDue { get; set; }
}

public sealed class UserInvoiceListResponse
{
    [JsonPropertyName("items")] public List<UserInvoiceDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("periods")] public List<string> Periods { get; set; } = new();
    [JsonPropertyName("stats")] public UserInvoiceStatsDto? Stats { get; set; }
}

public sealed class UserInvoiceItemDto
{
    [JsonPropertyName("fee_type")] public string FeeType { get; set; } = string.Empty;
    [JsonPropertyName("description")] public string Description { get; set; } = string.Empty;
    [JsonPropertyName("quantity")] public decimal Quantity { get; set; }
    [JsonPropertyName("quantity_label")] public string? QuantityLabel { get; set; }
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
    [JsonPropertyName("amount")] public decimal Amount { get; set; }
    [JsonPropertyName("unit")] public string? Unit { get; set; }
}

public sealed class UserInvoiceDetailDto
{
    [JsonPropertyName("invoice_id")] public long InvoiceId { get; set; }
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("billing_period")] public string? BillingPeriod { get; set; }
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("paid_amount")] public decimal PaidAmount { get; set; }
    [JsonPropertyName("remaining_amount")] public decimal RemainingAmount { get; set; }
    [JsonPropertyName("due_date")] public string DueDate { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("items")] public List<UserInvoiceItemDto> Items { get; set; } = new();
}

public sealed class UserNotificationStatsDto
{
    [JsonPropertyName("unread")] public long Unread { get; set; }
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("feedback_total")] public long FeedbackTotal { get; set; }
    [JsonPropertyName("feedback_pending")] public long FeedbackPending { get; set; }
}

public sealed class UserNotificationListResponse
{
    [JsonPropertyName("items")] public List<UserNotificationDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("stats")] public UserNotificationStatsDto? Stats { get; set; }
}

public sealed class UserFeedbackDto
{
    [JsonPropertyName("feedback_id")] public long FeedbackId { get; set; }
    [JsonPropertyName("notification_id")] public long? NotificationId { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("description")] public string Description { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("image_url")] public string? ImageUrl { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "PENDING";
    [JsonPropertyName("admin_reply")] public string? AdminReply { get; set; }
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = string.Empty;
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("resolved_at")] public string? ResolvedAt { get; set; }
}

public sealed class UserListWrapper<T>
{
    [JsonPropertyName("items")] public List<T> Items { get; set; } = new();
}
