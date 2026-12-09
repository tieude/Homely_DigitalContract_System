using System.Text.Json;
using System.Text.Json.Serialization;
using Homely.Client.Shared.Api;
using Homely.Client.Shared.Dtos;

namespace Homely.Client.Shared.Contracts;

public sealed class ContractKpiDto
{
    [JsonPropertyName("total_contracts")] public int TotalContracts { get; set; }
    [JsonPropertyName("pending_sign_count")] public int PendingSignCount { get; set; }
    [JsonPropertyName("active_count")] public int ActiveCount { get; set; }
    [JsonPropertyName("expiring_or_ended_count")] public int ExpiringOrEndedCount { get; set; }
}

public sealed class ContractDetailDto
{
    [JsonPropertyName("contract_id")] public long ContractId { get; set; }
    [JsonPropertyName("contract_code")] public string ContractCode { get; set; } = string.Empty;
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("contract_type")] public string ContractType { get; set; } = "LEASE";
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("building_block")] public string? BuildingBlock { get; set; }
    [JsonPropertyName("floor_no")] public int? FloorNo { get; set; }
    [JsonPropertyName("area_m2")] public decimal? AreaM2 { get; set; }

    [JsonPropertyName("admin_id")] public long AdminId { get; set; }
    [JsonPropertyName("admin_name")] public string AdminName { get; set; } = string.Empty;
    [JsonPropertyName("admin_email")] public string? AdminEmail { get; set; }
    [JsonPropertyName("admin_cccd")] public string? AdminCccd { get; set; }
    [JsonPropertyName("admin_cccd_masked")] public string? AdminCccdMasked { get; set; }
    [JsonPropertyName("admin_phone")] public string? AdminPhone { get; set; }

    [JsonPropertyName("resident_id")] public long ResidentId { get; set; }
    [JsonPropertyName("resident_name")] public string ResidentName { get; set; } = string.Empty;
    [JsonPropertyName("resident_email")] public string? ResidentEmail { get; set; }
    [JsonPropertyName("resident_cccd")] public string? ResidentCccd { get; set; }
    [JsonPropertyName("resident_cccd_masked")] public string? ResidentCccdMasked { get; set; }
    [JsonPropertyName("resident_phone")] public string? ResidentPhone { get; set; }

    [JsonPropertyName("start_date")] public string StartDate { get; set; } = string.Empty;
    [JsonPropertyName("end_date")] public string EndDate { get; set; } = string.Empty;
    [JsonPropertyName("lease_months")] public int LeaseMonths { get; set; } = 6;
    [JsonPropertyName("monthly_price")] public decimal MonthlyPrice { get; set; }
    [JsonPropertyName("deposit_amount")] public decimal DepositAmount { get; set; }
    [JsonPropertyName("payment_cycle_months")] public int PaymentCycleMonths { get; set; } = 1;
    [JsonPropertyName("terms_content")] public string TermsContent { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = "Draft";

    [JsonPropertyName("contract_hash_sha256")] public string? ContractHashSha256 { get; set; }
    [JsonPropertyName("admin_signature_base64")] public string? AdminSignatureBase64 { get; set; }
    [JsonPropertyName("admin_certificate_pem")] public string? AdminCertificatePem { get; set; }
    [JsonPropertyName("admin_cert_serial")] public string? AdminCertSerial { get; set; }
    [JsonPropertyName("admin_signer_name")] public string? AdminSignerName { get; set; }
    [JsonPropertyName("admin_signed_at")] public string? AdminSignedAt { get; set; }

    [JsonPropertyName("resident_signature_base64")] public string? ResidentSignatureBase64 { get; set; }
    [JsonPropertyName("resident_certificate_pem")] public string? ResidentCertificatePem { get; set; }
    [JsonPropertyName("resident_cert_serial")] public string? ResidentCertSerial { get; set; }
    [JsonPropertyName("resident_signer_name")] public string? ResidentSignerName { get; set; }
    [JsonPropertyName("resident_signed_at")] public string? ResidentSignedAt { get; set; }

    [JsonPropertyName("ca_issuer")] public string? CaIssuer { get; set; }
    [JsonPropertyName("is_verified")] public bool IsVerified { get; set; }
    [JsonPropertyName("verified_at")] public string? VerifiedAt { get; set; }
    [JsonPropertyName("file_path")] public string? FilePath { get; set; }
    [JsonPropertyName("liquidation_reason")] public string? LiquidationReason { get; set; }
    [JsonPropertyName("liquidated_at")] public string? LiquidatedAt { get; set; }
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
    [JsonPropertyName("updated_at")] public string? UpdatedAt { get; set; }

    [JsonPropertyName("signature_logs")] public List<ContractSignatureLogDto>? SignatureLogs { get; set; }
    [JsonPropertyName("revision_requests")] public List<ContractRevisionRequestDto>? RevisionRequests { get; set; }
}

public sealed class ContractSummaryResponseDto
{
    [JsonPropertyName("kpis")] public ContractKpiDto Kpis { get; set; } = new();
    [JsonPropertyName("items")] public List<ContractDetailDto> Items { get; set; } = new();
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("page")] public int Page { get; set; } = 1;
    [JsonPropertyName("page_size")] public int PageSize { get; set; } = 20;
    [JsonPropertyName("total_pages")] public int TotalPages { get; set; } = 1;
}

public sealed class ContractSignatureLogDto
{
    [JsonPropertyName("log_id")] public long LogId { get; set; }
    [JsonPropertyName("signer_role")] public string SignerRole { get; set; } = string.Empty;
    [JsonPropertyName("signer_name")] public string? SignerName { get; set; }
    [JsonPropertyName("signer_email")] public string? SignerEmail { get; set; }
    [JsonPropertyName("cert_serial")] public string? CertSerial { get; set; }
    [JsonPropertyName("ca_issuer")] public string? CaIssuer { get; set; }
    [JsonPropertyName("action")] public string Action { get; set; } = string.Empty;
    [JsonPropertyName("contract_hash")] public string? ContractHash { get; set; }
    [JsonPropertyName("is_valid")] public bool? IsValid { get; set; }
    [JsonPropertyName("details")] public string? Details { get; set; }
    [JsonPropertyName("signed_at")] public string? SignedAt { get; set; }
}

public sealed class ContractRevisionRequestDto
{
    [JsonPropertyName("request_id")] public long RequestId { get; set; }
    [JsonPropertyName("contract_id")] public long? ContractId { get; set; }
    [JsonPropertyName("contract_code")] public string? ContractCode { get; set; }
    [JsonPropertyName("requester_name")] public string? RequesterName { get; set; }
    [JsonPropertyName("request_type")] public string RequestType { get; set; } = string.Empty;
    [JsonPropertyName("request_notes")] public string RequestNotes { get; set; } = string.Empty;
    [JsonPropertyName("admin_response")] public string? AdminResponse { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
}

public sealed class VerifySignerInfoDto
{
    [JsonPropertyName("party")] public string Party { get; set; } = string.Empty;
    [JsonPropertyName("role_label")] public string RoleLabel { get; set; } = string.Empty;
    [JsonPropertyName("full_name")] public string? FullName { get; set; }
    [JsonPropertyName("email")] public string? Email { get; set; }
    [JsonPropertyName("cccd_masked")] public string? CccdMasked { get; set; }
    [JsonPropertyName("cert_serial")] public string? CertSerial { get; set; }
    [JsonPropertyName("ca_issuer")] public string? CaIssuer { get; set; }
    [JsonPropertyName("signed_at")] public string? SignedAt { get; set; }
    [JsonPropertyName("is_signed")] public bool IsSigned { get; set; }
    [JsonPropertyName("ca_valid")] public bool? CaValid { get; set; }
    [JsonPropertyName("revocation_status")] public string? RevocationStatus { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
}

public sealed class VerifyIntegrityDto
{
    [JsonPropertyName("passed")] public bool Passed { get; set; }
    [JsonPropertyName("claimed_hash")] public string? ClaimedHash { get; set; }
    [JsonPropertyName("computed_hash")] public string? ComputedHash { get; set; }
    [JsonPropertyName("details")] public string? Details { get; set; }
}

public sealed class VerifyContractBriefDto
{
    [JsonPropertyName("contract_id")] public long ContractId { get; set; }
    [JsonPropertyName("contract_code")] public string ContractCode { get; set; } = string.Empty;
    [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
    [JsonPropertyName("room_code")] public string RoomCode { get; set; } = string.Empty;
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("start_date")] public string StartDate { get; set; } = string.Empty;
    [JsonPropertyName("end_date")] public string EndDate { get; set; } = string.Empty;
    [JsonPropertyName("is_verified")] public bool IsVerified { get; set; }
    [JsonPropertyName("verified_at")] public string? VerifiedAt { get; set; }
}

public sealed class VerifyResponseDto
{
    [JsonPropertyName("is_valid")] public bool IsValid { get; set; }
    [JsonPropertyName("ca_reachable")] public bool? CaReachable { get; set; }
    [JsonPropertyName("verdict")] public string Verdict { get; set; } = string.Empty;
    [JsonPropertyName("contract_code")] public string? ContractCode { get; set; }
    [JsonPropertyName("contract")] public VerifyContractBriefDto? Contract { get; set; }
    [JsonPropertyName("integrity_check")] public VerifyIntegrityDto? IntegrityCheck { get; set; }
    [JsonPropertyName("signers")] public List<VerifySignerInfoDto>? Signers { get; set; }
    [JsonPropertyName("signature_logs")] public List<ContractSignatureLogDto>? SignatureLogs { get; set; }
    [JsonPropertyName("contract_content")] public string? ContractContent { get; set; }
}

public sealed class CaCertStatusDto
{
    [JsonPropertyName("has_certificate")] public bool HasCertificate { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("serial_number")] public string? SerialNumber { get; set; }
    [JsonPropertyName("full_name")] public string? FullName { get; set; }
    [JsonPropertyName("valid_to")] public string? ValidTo { get; set; }
}

public sealed class ContractRequestItemDto
{
    [JsonPropertyName("request_id")] public long RequestId { get; set; }
    [JsonPropertyName("contract_id")] public long? ContractId { get; set; }
    [JsonPropertyName("contract_code")] public string? ContractCode { get; set; }
    [JsonPropertyName("contract_status")] public string? ContractStatus { get; set; }
    [JsonPropertyName("requester_id")] public long RequesterId { get; set; }
    [JsonPropertyName("requester_name")] public string RequesterName { get; set; } = string.Empty;
    [JsonPropertyName("requester_email")] public string? RequesterEmail { get; set; }
    [JsonPropertyName("room_id")] public long? RoomId { get; set; }
    [JsonPropertyName("room_code")] public string? RoomCode { get; set; }
    [JsonPropertyName("monthly_price")] public decimal? MonthlyPrice { get; set; }
    [JsonPropertyName("request_type")] public string RequestType { get; set; } = string.Empty;
    [JsonPropertyName("expected_start_date")] public string? ExpectedStartDate { get; set; }
    [JsonPropertyName("lease_months")] public int? LeaseMonths { get; set; }
    [JsonPropertyName("request_notes")] public string RequestNotes { get; set; } = string.Empty;
    [JsonPropertyName("admin_response")] public string? AdminResponse { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
    [JsonPropertyName("created_at")] public string? CreatedAt { get; set; }
}

public sealed class AcceptRequestResultDto
{
    [JsonPropertyName("branch")] public string Branch { get; set; } = string.Empty;
    [JsonPropertyName("request_id")] public long RequestId { get; set; }
    [JsonPropertyName("resident_id")] public long ResidentId { get; set; }
    [JsonPropertyName("resident_name")] public string? ResidentName { get; set; }
    [JsonPropertyName("room_id")] public long RoomId { get; set; }
    [JsonPropertyName("room_code")] public string? RoomCode { get; set; }
    [JsonPropertyName("start_date")] public string? StartDate { get; set; }
    [JsonPropertyName("end_date")] public string? EndDate { get; set; }
    [JsonPropertyName("lease_months")] public int LeaseMonths { get; set; } = 6;
    [JsonPropertyName("monthly_price")] public decimal MonthlyPrice { get; set; }
    [JsonPropertyName("deposit_amount")] public decimal DepositAmount { get; set; }
    [JsonPropertyName("total_amount")] public decimal TotalAmount { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("terms_content")] public string? TermsContent { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
}

public static class ContractApi
{
    public static Task<ContractSummaryResponseDto?> GetSummaryAsync(
        string? status = null, long? roomId = null, string? search = null, int page = 1, int pageSize = 20)
    {
        var qs = $"?page={page}&page_size={pageSize}";
        if (!string.IsNullOrWhiteSpace(status) && status != "ALL") qs += $"&status={Uri.EscapeDataString(status)}";
        if (roomId.HasValue && roomId.Value > 0) qs += $"&room_id={roomId.Value}";
        if (!string.IsNullOrWhiteSpace(search)) qs += $"&search={Uri.EscapeDataString(search.Trim())}";
        return BaseApiClient.GetAsync<ContractSummaryResponseDto>($"/api/contracts/summary{qs}");
    }

    public static Task<List<ContractDetailDto>?> ListAllAsync() =>
        BaseApiClient.GetAsync<List<ContractDetailDto>>("/api/contracts");

    public static Task<ContractDetailDto?> GetDetailAsync(long contractId) =>
        BaseApiClient.GetAsync<ContractDetailDto>($"/api/contracts/{contractId}");

    public static Task<ContractDetailDto?> CreateAsync(object body) =>
        BaseApiClient.PostAsync<ContractDetailDto>("/api/contracts", body);

    public static Task<ContractDetailDto?> UpdateAsync(long contractId, object body) =>
        BaseApiClient.PutAsync<ContractDetailDto>($"/api/contracts/{contractId}", body);

    public static Task<MessageResponse?> DeleteAsync(long contractId) =>
        BaseApiClient.DeleteAsync<MessageResponse>($"/api/contracts/{contractId}");

    public static Task<MessageResponse?> ApproveRequestAsync(long contractId) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/approve-request");

    public static Task<MessageResponse?> SendToResidentAsync(long contractId) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/send-to-resident");

    public static Task<JsonElement> RequestOtpAsync(long contractId, string signerRole) =>
        BaseApiClient.PostAsync<JsonElement>($"/api/contracts/{contractId}/request-otp?signer_role={Uri.EscapeDataString(signerRole)}");

    public static Task<MessageResponse?> AdminSignAsync(long contractId, string otp, string pin = "123456") =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/admin-sign", new { otp, pin });

    public static Task<MessageResponse?> RevokeAsync(long contractId) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/revoke");

    public static Task<MessageResponse?> UserSignAsync(long contractId, string otp, string pin = "123456") =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/user-sign", new { otp, pin });

    public static Task<MessageResponse?> UserRejectAsync(long contractId, string reason) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/user-reject", new { reason });

    public static Task<ContractDetailDto?> RenewAsync(long contractId, string newEndDate, decimal? newMonthlyPrice, string? notes) =>
        BaseApiClient.PostAsync<ContractDetailDto>($"/api/contracts/{contractId}/renew", new { new_end_date = newEndDate, new_monthly_price = newMonthlyPrice, notes });

    public static Task<MessageResponse?> LiquidateAsync(long contractId, string action, string reason) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/liquidate", new { action, reason });

    public static Task<JsonElement> ExportJsonAsync(long contractId) =>
        BaseApiClient.GetAsync<JsonElement>($"/api/contracts/{contractId}/export-json");

    public static Task<byte[]> ExportPdfAsync(long contractId) =>
        BaseApiClient.GetBytesAsync($"/api/contracts/{contractId}/export-pdf");

    public static Task<VerifyResponseDto?> Verify1ClickAsync(long contractId) =>
        BaseApiClient.PostAsync<VerifyResponseDto>($"/api/contracts/{contractId}/verify-1click");

    public static Task<VerifyResponseDto?> VerifyOfflineAsync(object envelope) =>
        BaseApiClient.PostAsync<VerifyResponseDto>("/api/contracts/verify-offline", envelope);

    public static Task<VerifyResponseDto?> VerifyLookupAsync(string? contractCode, string? contractHash, string? signature, string? certSerial) =>
        BaseApiClient.PostAsync<VerifyResponseDto>("/api/contracts/verify-lookup", new
        {
            contract_code = contractCode,
            contract_hash = contractHash,
            signature,
            cert_serial = certSerial
        });

    public static Task<CaCertStatusDto?> GetCertStatusAsync(string cccd) =>
        BaseApiClient.GetAsync<CaCertStatusDto>($"/api/ca/cert-status/{Uri.EscapeDataString(cccd)}");

    public static Task<MessageResponse?> CreateRevisionRequestAsync(long contractId, long? roomId, string requestType, string notes) =>
        BaseApiClient.PostAsync<MessageResponse>("/api/contract-requests", new
        {
            contract_id = contractId,
            room_id = roomId,
            request_type = requestType,
            request_notes = notes
        });

    public static Task<MessageResponse?> CreateRequestAsync(object body) =>
        BaseApiClient.PostAsync<MessageResponse>("/api/contract-requests", body);

    public static Task<List<ContractRequestItemDto>?> ListRequestsAsync(string? status = null)
    {
        var qs = string.IsNullOrWhiteSpace(status) || status == "ALL" ? "" : $"?status={Uri.EscapeDataString(status)}";
        return BaseApiClient.GetAsync<List<ContractRequestItemDto>>($"/api/contract-requests{qs}");
    }

    public static Task<MessageResponse?> ReplyRequestAsync(long requestId, string message) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contract-requests/{requestId}/reply", new { message });

    public static Task<MessageResponse?> CancelRequestAsync(long requestId) =>
        BaseApiClient.PutAsync<MessageResponse>($"/api/contract-requests/{requestId}/cancel");

    public static Task<AcceptRequestResultDto?> AcceptRequestAsync(long requestId, string? adminResponse = null) =>
        BaseApiClient.PostAsync<AcceptRequestResultDto>($"/api/admin/contract-requests/{requestId}/accept", new { admin_response = adminResponse });

    public static Task<MessageResponse?> RejectRequestAsync(long requestId, string adminResponse) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/admin/contract-requests/{requestId}/reject", new { admin_response = adminResponse });

    public static Task<MessageResponse?> RejectAndRequestEditAsync(long contractId, string reason) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/reject-and-request-edit", new { reason });

    public static Task<JsonElement> RequestEarlyTerminationAsync(long contractId) =>
        BaseApiClient.PostAsync<JsonElement>($"/api/contracts/{contractId}/request-early-termination");

    public static Task<MessageResponse?> ConfirmEarlyTerminationAsync(long contractId, string otpCode, string? reason = null) =>
        BaseApiClient.PostAsync<MessageResponse>($"/api/contracts/{contractId}/confirm-early-termination", new { otp_code = otpCode, reason });

    public static string FormatStatus(string? status) => status switch
    {
        "Draft" => "Nháp / Thương lượng",
        "Pending_User_Sign" or "ChoUserKy" => "Chờ user ký",
        "HieuLuc" or "Completed" or "Active" => "Có hiệu lực",
        "HetHan" or "Expired" => "Đã hết hạn",
        "ChamDutTruocThoiHan" => "Chấm dứt trước thời hạn",
        _ => status ?? "-"
    };

    public static (Color Fore, Color Back) GetStatusColors(string? status) => status switch
    {
        "Pending_User_Sign" or "ChoUserKy" => (ColorTranslator.FromHtml("#D97706"), ColorTranslator.FromHtml("#FEF3C7")),
        "HieuLuc" or "Completed" or "Active" => (ColorTranslator.FromHtml("#15803D"), ColorTranslator.FromHtml("#DCFCE7")),
        "HetHan" or "Expired" => (ColorTranslator.FromHtml("#9A3412"), ColorTranslator.FromHtml("#FFEDD5")),
        "ChamDutTruocThoiHan" => (ColorTranslator.FromHtml("#B91C1C"), ColorTranslator.FromHtml("#FEE2E2")),
        _ => (ColorTranslator.FromHtml("#475569"), ColorTranslator.FromHtml("#F1F5F9")),
    };

    public static bool IsSignedLegalState(string? status) =>
        status is "HieuLuc" or "HetHan" or "ChamDutTruocThoiHan" or "Completed" or "Active" or "Expired";

    public static string FormatRequestStatus(string? status) => status switch
    {
        "DaTiepNhan" or "Pending" => "Đã tiếp nhận",
        "DangThaoLuan" => "Đã phản hồi",
        "DaChapNhan" or "Approved" or "Processed" => "Được chấp nhận",
        "BiTuChoi" or "Rejected" => "Bị từ chối",
        "DaHuy" => "Đã hủy",
        _ => status ?? "-"
    };

    public static string FormatRequestType(string? rtype) => rtype switch
    {
        "TaoHopDong" => "Tạo hợp đồng mới",
        "ChinhSuaNhap" or "REVISION_REQUEST" => "Chỉnh sửa bản nháp",
        _ => rtype ?? "-"
    };
}
