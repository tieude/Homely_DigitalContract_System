using System.Text.Json.Serialization;

namespace Homely.Client.Admin.Dtos;

public sealed class AdminDashboardDto
{
    [JsonPropertyName("total_rooms")] public long TotalRooms { get; set; }
    [JsonPropertyName("total_residents")] public long TotalResidents { get; set; }
    [JsonPropertyName("unpaid_invoices")] public long UnpaidInvoices { get; set; }
    [JsonPropertyName("pending_requests")] public long PendingRequests { get; set; }
    [JsonPropertyName("recent_invoices")] public List<AdminInvoiceSummaryDto> RecentInvoices { get; set; } = new();
    [JsonPropertyName("recent_requests")] public List<AdminRequestSummaryDto> RecentRequests { get; set; } = new();
}

public sealed class AdminInvoiceSummaryDto
{
    [JsonPropertyName("invoice_id")] public long InvoiceId { get; set; }
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("due_date")] public string DueDate { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class AdminRequestSummaryDto
{
    [JsonPropertyName("request_id")] public long RequestId { get; set; }
    [JsonPropertyName("room_code")] public string? RoomCode { get; set; }
    [JsonPropertyName("resident_name")] public string ResidentName { get; set; } = string.Empty;
    [JsonPropertyName("request_type")] public string RequestType { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class RoomDto
{
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("room_name")] public string? RoomName { get; set; }
    [JsonPropertyName("building_block")] public string BuildingBlock { get; set; } = "A";
    [JsonPropertyName("floor_no")] public int FloorNo { get; set; }
    [JsonPropertyName("area_m2")] public decimal AreaM2 { get; set; }
    [JsonPropertyName("rent_price")] public decimal RentPrice { get; set; }
    [JsonPropertyName("deposit_amount")] public decimal DepositAmount { get; set; }
    [JsonPropertyName("max_occupants")] public int MaxOccupants { get; set; }
    [JsonPropertyName("amenities")] public string? Amenities { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "AVAILABLE";
}

public sealed class RoomFiltersDto
{
    [JsonPropertyName("building_blocks")] public List<string> BuildingBlocks { get; set; } = new();
    [JsonPropertyName("floors")] public List<int> Floors { get; set; } = new();
}

public sealed class RoomResidentDto
{
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("phone")] public string? Phone { get; set; }
    [JsonPropertyName("email")] public string? Email { get; set; }
    [JsonPropertyName("move_in_date")] public string? MoveInDate { get; set; }
}

public sealed class RoomContractBriefDto
{
    [JsonPropertyName("contract_code")] public string ContractCode { get; set; } = string.Empty;
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("resident_name")] public string ResidentName { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class RoomResidentsResponseDto
{
    [JsonPropertyName("items")] public List<RoomResidentDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("contracts")] public List<RoomContractBriefDto> Contracts { get; set; } = new();
}

public sealed class RoomStatsDto
{
    [JsonPropertyName("total_rooms")] public long TotalRooms { get; set; }
    [JsonPropertyName("available_rooms")] public long AvailableRooms { get; set; }
    [JsonPropertyName("registered_rooms")] public long RegisteredRooms { get; set; }
    [JsonPropertyName("maintenance_rooms")] public long MaintenanceRooms { get; set; }
}

public sealed class AdminUserDto
{
    [JsonPropertyName("user_id")] public long UserId { get; set; }
    [JsonPropertyName("username")] public string? Username { get; set; }
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("email")] public string? Email { get; set; }
    [JsonPropertyName("phone")] public string? Phone { get; set; }
    [JsonPropertyName("cccd")] public string? Cccd { get; set; }
    [JsonPropertyName("cccd_masked")] public string? CccdMasked { get; set; }
    [JsonPropertyName("date_of_birth")] public string? DateOfBirth { get; set; }
    [JsonPropertyName("gender")] public string? Gender { get; set; }
    [JsonPropertyName("address")] public string? Address { get; set; }
    [JsonPropertyName("email_verified")] public bool EmailVerified { get; set; }
    [JsonPropertyName("is_deleted")] public bool IsDeleted { get; set; }
    [JsonPropertyName("room_id")] public long? RoomId { get; set; }
    [JsonPropertyName("room_code")] public string? RoomCode { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "ACTIVE";
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
}

public sealed class AdminUserStatsDto
{
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("active")] public long Active { get; set; }
    [JsonPropertyName("locked")] public long Locked { get; set; }
    [JsonPropertyName("created_month")] public long CreatedMonth { get; set; }
}

public sealed class AdminUserListResponse
{
    [JsonPropertyName("items")] public List<AdminUserDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("page")] public int Page { get; set; } = 1;
    [JsonPropertyName("page_size")] public int PageSize { get; set; } = 20;
    [JsonPropertyName("stats")] public AdminUserStatsDto? Stats { get; set; }
}

public sealed class AdminRoomOptionDto
{
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class ContractDto
{
    [JsonPropertyName("contract_id")] public long ContractId { get; set; }
    [JsonPropertyName("contract_code")] public string ContractCode { get; set; } = string.Empty;
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("resident_id")] public long ResidentId { get; set; }
    [JsonPropertyName("resident_name")] public string ResidentName { get; set; } = string.Empty;
    [JsonPropertyName("start_date")] public string StartDate { get; set; } = string.Empty;
    [JsonPropertyName("end_date")] public string EndDate { get; set; } = string.Empty;
    [JsonPropertyName("monthly_price")] public decimal MonthlyPrice { get; set; }
    [JsonPropertyName("deposit_amount")] public decimal DepositAmount { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "Draft";
    [JsonPropertyName("contract_hash_sha256")] public string? ContractHashSha256 { get; set; }
}

public sealed class AdminInvoiceDto
{
    [JsonPropertyName("invoice_id")] public long InvoiceId { get; set; }
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("paid_amount")] public decimal PaidAmount { get; set; }
    [JsonPropertyName("remaining_amount")] public decimal RemainingAmount { get; set; }
    [JsonPropertyName("is_demo")] public bool IsDemo { get; set; }
    [JsonPropertyName("due_date")] public string DueDate { get; set; } = string.Empty;
    [JsonPropertyName("billing_month")] public string? BillingMonth { get; set; }
    [JsonPropertyName("billing_period")] public string? BillingPeriod { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class InvoiceItemDto
{
    [JsonPropertyName("item_id")] public long ItemId { get; set; }
    [JsonPropertyName("fee_type")] public string FeeType { get; set; } = "OTHER";
    [JsonPropertyName("description")] public string Description { get; set; } = string.Empty;
    [JsonPropertyName("quantity")] public decimal Quantity { get; set; }
    [JsonPropertyName("quantity_label")] public string? QuantityLabel { get; set; }
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
    [JsonPropertyName("amount")] public decimal Amount { get; set; }
    [JsonPropertyName("unit")] public string? Unit { get; set; }
}

public sealed class AdminInvoiceDetailDto
{
    [JsonPropertyName("invoice_id")] public long InvoiceId { get; set; }
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("paid_amount")] public decimal PaidAmount { get; set; }
    [JsonPropertyName("remaining_amount")] public decimal RemainingAmount { get; set; }
    [JsonPropertyName("billing_period")] public string? BillingPeriod { get; set; }
    [JsonPropertyName("due_date")] public string DueDate { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("items")] public List<InvoiceItemDto> Items { get; set; } = new();
}

public sealed class InvoiceSummaryDto
{
    [JsonPropertyName("total")] public decimal Total { get; set; }
    [JsonPropertyName("unpaid")] public decimal Unpaid { get; set; }
    [JsonPropertyName("paid")] public decimal Paid { get; set; }
    [JsonPropertyName("overdue")] public decimal Overdue { get; set; }
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("paid_amount")] public decimal PaidAmount { get; set; }
    [JsonPropertyName("demo_received")] public decimal DemoReceived { get; set; }
    [JsonPropertyName("outstanding")] public decimal Outstanding { get; set; }
}

public sealed class AdminInvoiceListResponse
{
    [JsonPropertyName("items")] public List<AdminInvoiceDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("summary")] public InvoiceSummaryDto? Summary { get; set; }
}

public sealed class PricingConfigDto
{
    [JsonPropertyName("pricing_id")] public long PricingId { get; set; }
    [JsonPropertyName("fee_code")] public string FeeCode { get; set; } = string.Empty;
    [JsonPropertyName("fee_name")] public string FeeName { get; set; } = string.Empty;
    [JsonPropertyName("unit")] public string Unit { get; set; } = string.Empty;
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
}

public sealed class InvoiceRoomOptionDto
{
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("rent_price")] public decimal RentPrice { get; set; }
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    public override string ToString() => $"{RoomCode} — {FullName}";
}

public sealed class InvoiceOptionsResponse
{
    [JsonPropertyName("rooms")] public List<InvoiceRoomOptionDto> Rooms { get; set; } = new();
    [JsonPropertyName("pricing")] public List<PricingConfigDto> Pricing { get; set; } = new();
    [JsonPropertyName("periods")] public List<string> Periods { get; set; } = new();
}

public sealed class RoomDebtDto
{
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("unpaid_count")] public long UnpaidCount { get; set; }
    [JsonPropertyName("outstanding")] public decimal Outstanding { get; set; }
}

public sealed class ReconciliationResponseDto
{
    [JsonPropertyName("sepay_transactions")] public List<SepayTransactionDto> SepayTransactions { get; set; } = new();
    [JsonPropertyName("payment_attempts")] public List<PaymentAttemptDto> PaymentAttempts { get; set; } = new();
}

public sealed class SepayTransactionDto
{
    [JsonPropertyName("sepay_record_id")] public long SepayRecordId { get; set; }
    [JsonPropertyName("payment_code")] public string? PaymentCode { get; set; }
    [JsonPropertyName("sepay_tx_id")] public string? SepayTxId { get; set; }
    [JsonPropertyName("invoice_code")] public string? InvoiceCode { get; set; }
    [JsonPropertyName("room_code")] public string? RoomCode { get; set; }
    [JsonPropertyName("transfer_amount")] public decimal TransferAmount { get; set; }
    [JsonPropertyName("content")] public string? Content { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("received_at")] public string ReceivedAt { get; set; } = string.Empty;
}

public sealed class PaymentAttemptDto
{
    [JsonPropertyName("payment_id")] public long PaymentId { get; set; }
    [JsonPropertyName("reference")] public string Reference { get; set; } = string.Empty;
    [JsonPropertyName("invoice_code")] public string InvoiceCode { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string? RoomCode { get; set; }
    [JsonPropertyName("full_name")] public string? FullName { get; set; }
    [JsonPropertyName("expected_amount")] public decimal ExpectedAmount { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class ServiceStatsDto
{
    [JsonPropertyName("total_services")] public long TotalServices { get; set; }
    [JsonPropertyName("fixed_services")] public long FixedServices { get; set; }
    [JsonPropertyName("optional_services")] public long OptionalServices { get; set; }
    [JsonPropertyName("active_subscribers")] public long ActiveSubscribers { get; set; }
}

public sealed class ServiceDto
{
    [JsonPropertyName("service_id")] public long ServiceId { get; set; }
    [JsonPropertyName("service_code")] public string ServiceCode { get; set; } = string.Empty;
    [JsonPropertyName("service_name")] public string ServiceName { get; set; } = string.Empty;
    [JsonPropertyName("category")] public string Category { get; set; } = "OTHER";
    [JsonPropertyName("service_type")] public string ServiceType { get; set; } = "Option";
    [JsonPropertyName("billing_unit")] public string BillingUnit { get; set; } = "Tháng";
    [JsonPropertyName("requires_vehicle_plate")] public bool RequiresVehiclePlate { get; set; }
    [JsonPropertyName("unit")] public string Unit { get; set; } = string.Empty;
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("is_metered")] public bool IsMetered { get; set; }
    [JsonPropertyName("requires_subscription")] public bool RequiresSubscription { get; set; }
    [JsonPropertyName("cho_phep_chon_so_luong")] public bool ChoPhepChonSoLuong { get; set; }
    [JsonPropertyName("max_slots")] public int? MaxSlots { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "ACTIVE";
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
    [JsonPropertyName("subscriber_count")] public long SubscriberCount { get; set; }
}

public sealed class ServicePagedResponseDto
{
    [JsonPropertyName("items")] public List<ServiceDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("page")] public int Page { get; set; } = 1;
    [JsonPropertyName("page_size")] public int PageSize { get; set; } = 10;
    [JsonPropertyName("total_pages")] public int TotalPages { get; set; } = 1;
}

public sealed class ServiceSubscriberDto
{
    [JsonPropertyName("subscription_id")] public long SubscriptionId { get; set; }
    [JsonPropertyName("user_id")] public long UserId { get; set; }
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string? RoomCode { get; set; }
    [JsonPropertyName("license_plate")] public string? LicensePlate { get; set; }
    [JsonPropertyName("quantity")] public int Quantity { get; set; } = 1;
    [JsonPropertyName("duration_value")] public int DurationValue { get; set; } = 1;
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("invoice_code")] public string? InvoiceCode { get; set; }
    [JsonPropertyName("invoice_status")] public string? InvoiceStatus { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("start_date")] public string? StartDate { get; set; }
    [JsonPropertyName("end_date")] public string? EndDate { get; set; }
    [JsonPropertyName("start_at")] public string? StartAt { get; set; }
    [JsonPropertyName("end_at")] public string? EndAt { get; set; }
    [JsonPropertyName("renew_count")] public int RenewCount { get; set; }
}

public sealed class AdminServiceSubscriptionDto
{
    [JsonPropertyName("subscription_id")] public long SubscriptionId { get; set; }
    [JsonPropertyName("service_id")] public long ServiceId { get; set; }
    [JsonPropertyName("service_code")] public string ServiceCode { get; set; } = string.Empty;
    [JsonPropertyName("service_name")] public string ServiceName { get; set; } = string.Empty;
    [JsonPropertyName("unit")] public string Unit { get; set; } = string.Empty;
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("email")] public string? Email { get; set; }
    [JsonPropertyName("room_id")] public long? RoomId { get; set; }
    [JsonPropertyName("room_code")] public string? RoomCode { get; set; }
    [JsonPropertyName("license_plate")] public string? LicensePlate { get; set; }
    [JsonPropertyName("quantity")] public int Quantity { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("start_date")] public string? StartDate { get; set; }
    [JsonPropertyName("end_date")] public string? EndDate { get; set; }
    [JsonPropertyName("reject_reason")] public string? RejectReason { get; set; }
}

public sealed class MeterReadingItemDto
{
    [JsonPropertyName("reading_id")] public long ReadingId { get; set; }
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("service_id")] public long ServiceId { get; set; }
    [JsonPropertyName("service_name")] public string ServiceName { get; set; } = string.Empty;
    [JsonPropertyName("unit")] public string Unit { get; set; } = string.Empty;
    [JsonPropertyName("billing_cycle_id")] public long BillingCycleId { get; set; }
    [JsonPropertyName("period_label")] public string PeriodLabel { get; set; } = string.Empty;
    [JsonPropertyName("previous_index")] public decimal PreviousIndex { get; set; }
    [JsonPropertyName("current_index")] public decimal CurrentIndex { get; set; }
    [JsonPropertyName("usage_amount")] public decimal UsageAmount { get; set; }
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("recorded_by_name")] public string? RecordedByName { get; set; }
}

public sealed class MeteredServiceOptionDto
{
    [JsonPropertyName("service_id")] public long ServiceId { get; set; }
    [JsonPropertyName("service_code")] public string ServiceCode { get; set; } = string.Empty;
    [JsonPropertyName("service_name")] public string ServiceName { get; set; } = string.Empty;
    [JsonPropertyName("unit")] public string Unit { get; set; } = string.Empty;
    [JsonPropertyName("unit_price")] public decimal UnitPrice { get; set; }
}

public sealed class BillingCycleOptionDto
{
    [JsonPropertyName("billing_cycle_id")] public long BillingCycleId { get; set; }
    [JsonPropertyName("period_label")] public string PeriodLabel { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
}

public sealed class MeterReadingsResponseDto
{
    [JsonPropertyName("items")] public List<MeterReadingItemDto> Items { get; set; } = new();
    [JsonPropertyName("rooms")] public List<AdminRoomOptionDto> Rooms { get; set; } = new();
    [JsonPropertyName("metered_services")] public List<MeteredServiceOptionDto> MeteredServices { get; set; } = new();
    [JsonPropertyName("billing_cycles")] public List<BillingCycleOptionDto> BillingCycles { get; set; } = new();
}

public sealed class NotificationStatsDto
{
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("sent")] public long Sent { get; set; }
    [JsonPropertyName("draft")] public long Draft { get; set; }
    [JsonPropertyName("sent_this_month")] public long SentThisMonth { get; set; }
}

public sealed class NotificationDto
{
    [JsonPropertyName("notification_id")] public long NotificationId { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
    [JsonPropertyName("category")] public string Category { get; set; } = string.Empty;
    [JsonPropertyName("event_date")] public string EventDate { get; set; } = string.Empty;
    [JsonPropertyName("target_type")] public string TargetType { get; set; } = string.Empty;
    [JsonPropertyName("target_list")] public string? TargetList { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "DRAFT";
    [JsonPropertyName("sender_name")] public string? SenderName { get; set; }
}

public sealed class AdminNotificationListResponse
{
    [JsonPropertyName("items")] public List<NotificationDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("stats")] public NotificationStatsDto? Stats { get; set; }
}

public sealed class NotificationTargetBlockDto
{
    [JsonPropertyName("block_name")] public string BlockName { get; set; } = string.Empty;
    [JsonPropertyName("resident_count")] public long ResidentCount { get; set; }
    [JsonPropertyName("room_count")] public long RoomCount { get; set; }
}

public sealed class NotificationTargetRoomDto
{
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("building_block")] public string BuildingBlock { get; set; } = string.Empty;
    [JsonPropertyName("resident_name")] public string? ResidentName { get; set; }
}

public sealed class AdminFeedbackDto
{
    [JsonPropertyName("feedback_id")] public long FeedbackId { get; set; }
    [JsonPropertyName("user_id")] public long UserId { get; set; }
    [JsonPropertyName("room_id")] public long? RoomId { get; set; }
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
    [JsonPropertyName("resident_name")] public string ResidentName { get; set; } = string.Empty;
    [JsonPropertyName("resident_phone")] public string? ResidentPhone { get; set; }
    [JsonPropertyName("resident_email")] public string? ResidentEmail { get; set; }
}

public sealed class AdminFeedbackListResponse
{
    [JsonPropertyName("items")] public List<AdminFeedbackDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public long Total { get; set; }
    [JsonPropertyName("pending_count")] public long PendingCount { get; set; }
}

public sealed class ProfileDto
{
    [JsonPropertyName("user_id")] public long UserId { get; set; }
    [JsonPropertyName("username")] public string? Username { get; set; }
    [JsonPropertyName("email")] public string? Email { get; set; }
    [JsonPropertyName("role")] public string Role { get; set; } = string.Empty;
    [JsonPropertyName("full_name")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("phone")] public string? Phone { get; set; }
    [JsonPropertyName("cccd_masked")] public string? CccdMasked { get; set; }
    [JsonPropertyName("date_of_birth")] public string? DateOfBirth { get; set; }
    [JsonPropertyName("gender")] public string? Gender { get; set; }
    [JsonPropertyName("address")] public string? Address { get; set; }
}

public sealed class SessionDto
{
    [JsonPropertyName("token_id")] public long TokenId { get; set; }
    [JsonPropertyName("device_info")] public string? DeviceInfo { get; set; }
    [JsonPropertyName("ip_address")] public string? IpAddress { get; set; }
    [JsonPropertyName("expires_at")] public string ExpiresAt { get; set; } = string.Empty;
    [JsonPropertyName("revoked_at")] public string? RevokedAt { get; set; }
}

public sealed class ItemsWrapper<T>
{
    [JsonPropertyName("items")] public List<T> Items { get; set; } = new();
}
