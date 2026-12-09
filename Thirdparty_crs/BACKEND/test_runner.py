import sys, os, hashlib, json
sys.path.insert(0, r"c:\DuAnVibeCode\duanma\Thirdparty_crs\BACKEND")

from starlette.testclient import TestClient
from ca_server import app, get_db_connection

with TestClient(app) as client:
    print("=== TEST 1: Health & Root CA ===")
    res = client.get("/api/ca/health")
    print("Health check:", res.status_code, res.json())
    assert res.status_code == 200

    res = client.get("/api/ca/root-cert")
    print("Root cert endpoint:", res.status_code, res.json()["subject"])
    assert res.status_code == 200

    print("\n=== TEST 2: OTP for Registration ===")
    res = client.post("/api/ca/send-otp", json={
        "cccd": "001099000001",
        "email": "admin.homely@gmail.com",
        "purpose": "REGISTER"
    })
    print("Send OTP Admin:", res.status_code, res.json()["message"])
    assert res.status_code == 200

    conn = get_db_connection()
    cur = conn.cursor()
    cur.execute("SELECT TOP 1 otp_code FROM dbo.ca_otps WHERE cccd = ? AND purpose = ? ORDER BY otp_id DESC", ("001099000001", "REGISTER"))
    admin_reg_otp = cur.fetchone()[0]
    print("Admin Register OTP from DB:", admin_reg_otp)

    print("\n=== TEST 3: Register Admin & Resident Certs ===")
    res = client.post("/api/ca/register-cert", json={
        "cccd": "001099000001",
        "full_name": "Trần Quản Trị",
        "email": "admin.homely@gmail.com",
        "phone": "0901112233",
        "role": "Admin",
        "pin": "123456",
        "otp": admin_reg_otp
    })
    print("Register Admin Cert result:", res.status_code, res.json()["status"], "Serial:", res.json()["serial_number"])
    assert res.status_code == 200
    admin_cert_pem = res.json()["certificate_pem"]

    res = client.post("/api/ca/send-otp", json={
        "cccd": "079099000002",
        "email": "resident.homely@gmail.com",
        "purpose": "REGISTER"
    })
    assert res.status_code == 200
    cur.execute("SELECT TOP 1 otp_code FROM dbo.ca_otps WHERE cccd = ? AND purpose = ? ORDER BY otp_id DESC", ("079099000002", "REGISTER"))
    res_reg_otp = cur.fetchone()[0]

    res = client.post("/api/ca/register-cert", json={
        "cccd": "079099000002",
        "full_name": "Nguyễn Văn Cư Dân",
        "email": "resident.homely@gmail.com",
        "phone": "0908889900",
        "role": "Resident",
        "pin": "123456",
        "otp": res_reg_otp
    })
    print("Register Resident Cert result:", res.status_code, res.json()["status"], "Serial:", res.json()["serial_number"])
    assert res.status_code == 200
    resident_cert_pem = res.json()["certificate_pem"]

    print("\n=== TEST 4: Check Cert Status ===")
    res = client.get("/api/ca/cert-status/079099000002")
    print("Resident Cert Status:", res.status_code, res.json()["status"], res.json()["full_name"])
    assert res.status_code == 200
    assert res.json()["status"] == "ACTIVE"

    print("\n=== TEST 5: Contract Signing Flow ===")
    contract_obj = {
        "contract_id": 101,
        "room_code": "A102",
        "monthly_rent": 7500000,
        "admin_cccd": "001099000001",
        "resident_cccd": "079099000002",
        "start_date": "2026-12-01",
        "end_date": "2027-12-01"
    }
    canonical_contract = json.dumps(contract_obj, sort_keys=True, separators=(",", ":"), ensure_ascii=False)
    contract_hash = hashlib.sha256(canonical_contract.encode("utf-8")).hexdigest().lower()
    print("Contract Hash SHA-256:", contract_hash)

    # Admin signs
    res = client.post("/api/ca/send-otp", json={
        "cccd": "001099000001",
        "purpose": "SIGN",
        "contract_hash_sha256": contract_hash
    })
    assert res.status_code == 200
    cur.execute("SELECT TOP 1 otp_code FROM dbo.ca_otps WHERE cccd = ? AND purpose = ? ORDER BY otp_id DESC", ("001099000001", "SIGN"))
    admin_sign_otp = cur.fetchone()[0]

    res = client.post("/api/ca/sign-hash", json={
        "cccd": "001099000001",
        "pin": "123456",
        "otp": admin_sign_otp,
        "contract_hash_sha256": contract_hash
    })
    print("Admin Sign result:", res.status_code, res.json()["status"])
    assert res.status_code == 200
    admin_sig_b64 = res.json()["signature_base64"]

    # Resident signs
    res = client.post("/api/ca/send-otp", json={
        "cccd": "079099000002",
        "purpose": "SIGN",
        "contract_hash_sha256": contract_hash
    })
    assert res.status_code == 200
    cur.execute("SELECT TOP 1 otp_code FROM dbo.ca_otps WHERE cccd = ? AND purpose = ? ORDER BY otp_id DESC", ("079099000002", "SIGN"))
    resident_sign_otp = cur.fetchone()[0]

    res = client.post("/api/ca/sign-hash", json={
        "cccd": "079099000002",
        "pin": "123456",
        "otp": resident_sign_otp,
        "contract_hash_sha256": contract_hash
    })
    print("Resident Sign result:", res.status_code, res.json()["status"])
    assert res.status_code == 200
    resident_sig_b64 = res.json()["signature_base64"]

    print("\n=== TEST 6: Verify 2-Party Contract ===")
    verify_payload = {
        "contract_data": contract_obj,
        "contract_hash_sha256": contract_hash,
        "admin_signature": {
            "cccd": "001099000001",
            "signature_base64": admin_sig_b64,
            "certificate_pem": admin_cert_pem
        },
        "resident_signature": {
            "cccd": "079099000002",
            "signature_base64": resident_sig_b64,
            "certificate_pem": resident_cert_pem
        }
    }
    res = client.post("/api/ca/verify-contract", json=verify_payload)
    print("Verify Contract is_valid:", res.json()["is_valid"])
    print("Verdict:", res.json()["verdict"])
    assert res.status_code == 200
    assert res.json()["is_valid"] == True

    print("\n=== TEST 7: Test Tampering Detection ===")
    tampered_obj = dict(contract_obj)
    tampered_obj["monthly_rent"] = 999999999
    tampered_payload = dict(verify_payload)
    tampered_payload["contract_data"] = tampered_obj
    res = client.post("/api/ca/verify-contract", json=tampered_payload)
    print("Tampered verify result is_valid:", res.json()["is_valid"])
    print("Tampered details:", res.json()["integrity_check"]["details"])
    assert res.json()["is_valid"] == False

    print("\n=== TEST 8: Check Audit Logs ===")
    res = client.get("/api/ca/audit-logs?limit=5")
    print("Audit logs count:", res.json()["count"])
    assert res.status_code == 200

    conn.close()
    print("\n" + "=" * 70)
    print(">>> TẤT CẢ 8 BƯỚC TEST TÍCH HỢP HOÀN TOÀN THÀNH CÔNG 100%! <<<")
    print("=" * 70)
