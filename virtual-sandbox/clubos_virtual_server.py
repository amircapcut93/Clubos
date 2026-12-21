#!/usr/bin/env python3
"""
ClubOS — ALPHA FITNESS GYM | Virtual Sandbox Server v2 (Zero-Dependency Python 3)
Runs the compiled React UI (src/ClubOS.Desktop/wwwroot-react) or HTML prototype
with an isolated SQLite database (virtual_clubos.db), exact 6-board Wi-Fi locker
topology (84 lockers), dual fingerprint terminals (.101 gate / .102 locker-only),
30-day auto-purge trash bin, payment history, shift closing, UTF-8 BOM CSV export,
20-step undo stack, Persian/Arabic normalized search, and full 12-tool JSON-RPC 2.0
MCP server — strictly bound to 127.0.0.1 with AllowNonLoopbackHardware = false and
UseCustomBuzzerFrames = false (zero packets sent to real gym hardware or live SQL).
"""

import argparse
import csv
import hashlib
import hmac
import secrets
import time
import io
import json
import mimetypes
import re
import sqlite3
import threading
from datetime import datetime, timedelta, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, urlparse

TEHRAN_TZ = timezone(timedelta(hours=3, minutes=30))
BASE_DIR = Path(__file__).resolve().parent
PROJECT_ROOT = BASE_DIR.parent
DEFAULT_WEB_ROOT = PROJECT_ROOT / "src" / "ClubOS.Desktop" / "wwwroot-react"
DB_PATH = BASE_DIR / "virtual_clubos.db"

# Exact 6-board Wi-Fi locker topology (total = 84 lockers)
BOARD_TOPOLOGY = [
    ("192.168.1.201", 1, 16),   # 16 lockers
    ("192.168.1.202", 17, 32),  # 16 lockers
    ("192.168.1.203", 33, 44),  # 12 lockers
    ("192.168.1.204", 45, 60),  # 16 lockers
    ("192.168.1.205", 61, 76),  # 16 lockers
    ("192.168.1.206", 77, 84),  # 8 lockers
]

BOARD_IPS = [b[0] for b in BOARD_TOPOLOGY]

MCP_TOOL_DEFS = [
    {"name": "clubos_get_dashboard", "description": "Get live virtual gym dashboard summary and hardware status"},
    {"name": "clubos_list_members", "description": "List members with optional search/status filter"},
    {"name": "clubos_register_member", "description": "Register a new gym member"},
    {"name": "clubos_open_locker", "description": "Send virtual open command to a locker (1-84)"},
    {"name": "clubos_checkin_locker", "description": "Check a member into a locker"},
    {"name": "clubos_checkout_locker", "description": "Release/check out an occupied locker"},
    {"name": "clubos_get_reports", "description": "Get financial, traffic, and attention reports"},
    {"name": "clubos_create_backup", "description": "Create a verified virtual backup with SHA-256"},
    {"name": "clubos_settle_debt", "description": "Settle remaining debt for a member"},
    {"name": "clubos_grant_grace", "description": "Grant temporary grace days (+1 or +2) to a member"},
    {"name": "clubos_hardware_diagnostics", "description": "Run loopback-only diagnostics on 6 locker boards and 2 terminals"},
    {"name": "clubos_simulate_fingerprint", "description": "Simulate fingerprint scan on .101 (gate) or .102 (locker-only)"},
]

UNDO_LIMIT = 20
TRASH_RETENTION_DAYS = 30
LOCK = threading.RLock()

_PERSIAN_ARABIC_DIGITS = str.maketrans("۰۱۲۳۴۵۶۷۸۹٠١٢٣٤٥٦٧٨٩", "01234567890123456789")


def is_valid_iranian_national_code(raw: str) -> bool:
    """Q10: Official 10-digit Iranian National Code Mod-11 checksum validation."""
    if not raw:
        return False
    code = normalize_fa(raw).replace("-", "").replace(" ", "")
    if len(code) != 10 or not code.isdigit():
        return False
    if len(set(code)) == 1:
        return False
    total = sum(int(code[i]) * (10 - i) for i in range(9))
    rem = total % 11
    check = int(code[9])
    return check == rem if rem < 2 else check == (11 - rem)


def normalize_fa(text: str) -> str:
    if not text:
        return ""
    s = str(text).strip().lower()
    s = s.replace("ي", "ی").replace("ك", "ک").replace("ة", "ه").replace("ؤ", "و").replace("أ", "ا").replace("إ", "ا")
    s = s.translate(_PERSIAN_ARABIC_DIGITS)
    return re.sub(r"\s+", " ", s)


def board_for_locker(num: int) -> tuple[str, int]:
    for ip, start, end in BOARD_TOPOLOGY:
        if start <= num <= end:
            return ip, (num - start) + 1
    raise ValueError(f"Locker number out of range (1-84): {num}")


def now_tehran() -> datetime:
    return datetime.now(TEHRAN_TZ)


def now_utc() -> datetime:
    return datetime.now(timezone.utc)


def now_utc_iso() -> str:
    return now_utc().strftime("%Y-%m-%dT%H:%M:%SZ")


def fmt_tehran_hm(dt: datetime | None = None) -> str:
    return (dt or now_tehran()).strftime("%H:%M")


def fmt_tehran_hms(dt: datetime | None = None) -> str:
    return (dt or now_tehran()).strftime("%H:%M:%S")


class VirtualClubState:
    def __init__(self, db_path: Path):
        self.db_path = db_path
        self.conn = sqlite3.connect(str(db_path), check_same_thread=False)
        self.conn.row_factory = sqlite3.Row
        self.live_checkin: dict | None = None
        self.undo_stack: list[dict] = []
        self.logs: list[dict] = []
        self.shift_closures: list[dict] = []
        self.live_test_connected = False
        # Q01 / Q02: Per-launch session token & masked MCP token
        self.session_token = "clubos_ui_" + secrets.token_hex(24)
        self.mcp_token = "clubos_mcp_" + secrets.token_hex(24)
        # Q13: Honest locker debounce & per-board circuit breaker state
        self.locker_debounce_until: dict[int, float] = {}
        self.board_failures: dict[str, int] = {}
        self.board_circuit_until: dict[str, float] = {}
        # Q19: Portable backup & encrypted mirror directories
        self.backup_dir = self.db_path.parent / "backups"
        self.mirror_dir = self.db_path.parent / "backups_mirror"
        # Q08: Active shift operator (name + role, no PIN in Phase 2)
        self.active_operator = "پذیرش شیفت"
        self.active_operator_role = "reception"
        # Q06: Idempotency keys to prevent double-click duplicate payment recording
        self.seen_idempotency_keys: set[str] = set()
        # Q22: Manual locker opens counter for Anti-Fraud Anomaly Radar
        self.manual_locker_opens_today = 0
        self.live_test_ip = "127.0.0.1"
        self.enroll_sessions: dict[int, dict] = {}
        self.settings = {
            "activeSkin": "alpha-dark",
            "lockerSize": "standard",
            "clubName": "ALPHA FITNESS GYM (حالت مجازی)",
            "fontScale": 100,
        }
        self.assistant_settings = {
            "provider": "offline",
            "model": "clubos-virtual-assistant",
            "hasApiKey": False,
            "mcpEnabled": True,
            "mcpPort": 43880,
        }
        self.conn.execute(
            """
            CREATE TABLE IF NOT EXISTS audit_logs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                category TEXT NOT NULL,
                action TEXT NOT NULL,
                actor TEXT NOT NULL,
                details TEXT NOT NULL,
                created_tehran TEXT NOT NULL
            )
            """
        )
        self.conn.commit()
        self._init_db()
        self.purge_expired_trash()
        self.add_log("سرور مجازی ClubOS روی 127.0.0.1 راه‌اندازی شد (ایزوله بدون دسترسی به سخت‌افزار واقعی).")

    def push_undo(self, item: dict):
        self.undo_stack.append(item)
        if len(self.undo_stack) > UNDO_LIMIT:
            self.undo_stack = self.undo_stack[-UNDO_LIMIT:]

    def write_audit(self, category: str, action: str, details: str, actor: str | None = None):
        who = (actor or self.active_operator or "پذیرش شیفت").strip()
        ts = fmt_tehran_hms()
        with LOCK:
            self.conn.execute(
                "INSERT INTO audit_logs (category, action, actor, details, created_tehran) VALUES (?,?,?,?,?)",
                (category, action, who, details, ts),
            )
            self.conn.commit()

    def select_spaced_next_locker(self) -> int | None:
        """Q21: Pick available locker maximizing distance from currently occupied lockers."""
        with LOCK:
            rows = self.conn.execute("SELECT number, state, is_enabled FROM lockers ORDER BY number").fetchall()
        avail = [r["number"] for r in rows if r["is_enabled"] and r["state"] == "available"]
        occ = [r["number"] for r in rows if r["state"] in ("occupied", "overdue")]
        if not avail:
            return None
        if not occ:
            return avail[0]
        return max(avail, key=lambda c: (min(abs(c - o) for o in occ), -c))

    def add_log(self, message: str):
        self.logs.insert(0, {"time": fmt_tehran_hms(), "message": message})
        if len(self.logs) > 80:
            self.logs = self.logs[:80]

    def _init_db(self):
        cur = self.conn.cursor()
        cur.executescript(
            """
            CREATE TABLE IF NOT EXISTS members (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                member_code TEXT NOT NULL,
                full_name TEXT NOT NULL,
                phone TEXT DEFAULT '',
                national_code TEXT DEFAULT '',
                gender TEXT DEFAULT 'آقا',
                plan_name TEXT DEFAULT 'بدنسازی هر روز',
                sessions_left INTEGER DEFAULT 26,
                sessions_total INTEGER DEFAULT 26,
                expiry_shamsi TEXT DEFAULT '۱۴۰۵/۱۰/۳۰',
                status TEXT DEFAULT 'active',
                has_insurance INTEGER DEFAULT 1,
                insurance_expiry TEXT DEFAULT '۱۴۰۶/۰۹/۲۰',
                paid_toman INTEGER DEFAULT 2500000,
                debt_toman INTEGER DEFAULT 0,
                discount_toman INTEGER DEFAULT 0,
                grace_days INTEGER DEFAULT 0,
                fingerprint_ids TEXT DEFAULT '[]',
                card_number TEXT DEFAULT '',
                reserved_locker INTEGER DEFAULT NULL,
                deleted_at_utc TEXT DEFAULT NULL
            );

            CREATE TABLE IF NOT EXISTS lockers (
                number INTEGER PRIMARY KEY,
                board_ip TEXT NOT NULL,
                port INTEGER NOT NULL,
                state TEXT DEFAULT 'available',
                is_enabled INTEGER DEFAULT 1,
                member_id INTEGER DEFAULT NULL,
                member_name TEXT DEFAULT '',
                entered_at TEXT DEFAULT '—',
                exited_at TEXT DEFAULT '—',
                entered_at_utc TEXT DEFAULT NULL,
                exited_at_utc TEXT DEFAULT NULL,
                reserved_for TEXT DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS checkins (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                member_id INTEGER NOT NULL,
                member_name TEXT NOT NULL,
                locker_number INTEGER,
                direction TEXT DEFAULT 'in',
                terminal TEXT DEFAULT '.101',
                time_label TEXT NOT NULL,
                created_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS payments (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                member_id INTEGER NOT NULL,
                paid_jalali TEXT NOT NULL,
                amount_toman INTEGER NOT NULL,
                method TEXT DEFAULT 'pos',
                discount_toman INTEGER DEFAULT 0,
                debt_toman INTEGER DEFAULT 0,
                missed_sessions INTEGER DEFAULT 0,
                note TEXT DEFAULT '',
                created_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS backups (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                file_name TEXT NOT NULL,
                created_jalali TEXT NOT NULL,
                size_kb INTEGER DEFAULT 184,
                sha256_short TEXT NOT NULL,
                verified INTEGER DEFAULT 1
            );
            """
        )
        # Ensure backward-compatible schema migration if opening an older DB
        cols = {r[1] for r in cur.execute("PRAGMA table_info(members)").fetchall()}
        if "deleted_at_utc" not in cols:
            cur.execute("ALTER TABLE members ADD COLUMN deleted_at_utc TEXT DEFAULT NULL")
        ccols = {r[1] for r in cur.execute("PRAGMA table_info(checkins)").fetchall()}
        if "terminal" not in ccols:
            cur.execute("ALTER TABLE checkins ADD COLUMN terminal TEXT DEFAULT '.101'")
        self.conn.commit()
        count = cur.execute("SELECT COUNT(*) FROM members").fetchone()[0]
        if count == 0:
            self.seed_demo_data()

    def reset_db(self):
        with LOCK:
            cur = self.conn.cursor()
            cur.executescript(
                """
                DELETE FROM checkins;
                DELETE FROM payments;
                DELETE FROM lockers;
                DELETE FROM members;
                DELETE FROM backups;
                DELETE FROM sqlite_sequence;
                """
            )
            self.conn.commit()
            self.undo_stack.clear()
            self.shift_closures.clear()
            self.live_checkin = None
            self.seed_demo_data()
            self.add_log("دیتابیس مجازی به حالت اولیه ریست شد.")

    def seed_demo_data(self):
        cur = self.conn.cursor()
        sample_members = [
            ("1001", "امیرحسین رضایی", "09131481001", "3030123456", "آقا", "بدنسازی هر روز", 22, 26, "۱۴۰۵/۱۰/۲۰", "active", 1, "۱۴۰۶/۰۸/۱۰", 2710000, 0, 0, 0, "[101,102]", "4001", 7, None),
            ("1002", "محمدمهدی کریمی", "09131481002", "3030223456", "آقا", "بدنسازی ۳ روز در هفته", 9, 12, "۱۴۰۵/۱۰/۱۵", "active", 1, "۱۴۰۶/۰۷/۱۵", 2000000, 210000, 0, 0, "[103]", "4002", None, None),
            ("1003", "علیرضا سالاری", "09131481003", "3030323456", "آقا", "بدنسازی هر روز", 3, 26, "۱۴۰۵/۱۰/۰۲", "expiring", 1, "۱۴۰۶/۰۶/۰۱", 2500000, 0, 200000, 0, "[104,105]", "4003", None, None),
            ("1004", "پویا محمودی", "09131481004", "3030423456", "آقا", "بدنسازی هر روز", 0, 26, "۱۴۰۵/۰۹/۲۵", "expired", 0, "", 2000000, 500000, 0, 1, "[106]", "4004", None, None),
            ("1005", "سعید جلالی", "09131481005", "3030523456", "آقا", "بدنسازی ۳ روز در هفته", 11, 12, "۱۴۰۵/۱۰/۲۸", "active", 1, "۱۴۰۶/۰۹/۰۵", 2210000, 0, 0, 0, "[107]", "4005", 12, None),
            ("1006", "مهدی افشاری", "09131481006", "3030623456", "آقا", "بدنسازی هر روز", 18, 26, "۱۴۰۵/۱۰/۱۸", "active", 1, "۱۴۰۶/۰۵/۲۰", 2500000, 0, 0, 0, "[108,109]", "4006", None, None),
            ("1007", "حسین نادری", "09131481007", "3030723456", "آقا", "بدنسازی ۳ روز در هفته", 2, 12, "۱۴۰۵/۱۰/۰۱", "expiring", 0, "", 1800000, 200000, 0, 0, "[110]", "4007", None, None),
            ("1008", "رضا شریفی", "09131481008", "3030823456", "آقا", "بدنسازی هر روز", 25, 26, "۱۴۰۵/۱۰/۲۹", "active", 1, "۱۴۰۶/۰۹/۲۵", 2710000, 0, 0, 0, "[111]", "4008", 21, None),
            ("1009", "کیانوش بهرامی", "09131481009", "3030923456", "آقا", "بدنسازی هر روز", 0, 26, "۱۴۰۵/۰۹/۲۰", "expired", 1, "۱۴۰۶/۰۳/۱۲", 2500000, 0, 0, 2, "[112]", "4009", None, None),
            ("1010", "فرهاد مرادی", "09131481010", "3031023456", "آقا", "بدنسازی ۳ روز در هفته", 8, 12, "۱۴۰۵/۱۰/۱۴", "active", 1, "۱۴۰۶/۰۹/۰۱", 2000000, 0, 210000, 0, "[113]", "4010", None, None),
            ("1011", "یاسین حیدری", "09131481011", "3031123456", "آقا", "بدنسازی هر روز", 15, 26, "۱۴۰۵/۱۰/۱۲", "active", 1, "۱۴۰۶/۰۴/۱۸", 2300000, 410000, 0, 0, "[114]", "4011", None, None),
            ("1012", "آرش قاسمی", "09131481012", "3031223456", "آقا", "بدنسازی هر روز", 20, 26, "۱۴۰۵/۱۰/۲۲", "active", 1, "۱۴۰۶/۰۸/۲۸", 2710000, 0, 0, 0, "[115,116]", "4012", None, None),
        ]
        cur.executemany(
            """
            INSERT INTO members (
                member_code, full_name, phone, national_code, gender, plan_name,
                sessions_left, sessions_total, expiry_shamsi, status, has_insurance,
                insurance_expiry, paid_toman, debt_toman, discount_toman, grace_days,
                fingerprint_ids, card_number, reserved_locker, deleted_at_utc
            ) VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)
            """,
            sample_members,
        )

        # Seed payment history
        now_u = now_utc()
        seed_payments = [
            (1, "۱۴۰۵/۰۸/۲۰", 2500000, "pos", 0, 0, 2, "تمدید ماهانه بدون بدهی", (now_u - timedelta(days=30)).strftime("%Y-%m-%dT%H:%M:%SZ")),
            (1, "۱۴۰۵/۰۹/۲۰", 2710000, "pos", 0, 0, 1, "تمدید + بیمه سالانه", (now_u - timedelta(days=2)).strftime("%Y-%m-%dT%H:%M:%SZ")),
            (2, "۱۴۰۵/۰۹/۱۵", 2000000, "card_to_card", 0, 210000, 3, "بیمه به‌صورت بدهی ثبت شد", (now_u - timedelta(days=5)).strftime("%Y-%m-%dT%H:%M:%SZ")),
            (3, "۱۴۰۵/۰۹/۰۲", 2500000, "cash", 200000, 0, 4, "تخفیف معرفی دوست", (now_u - timedelta(days=18)).strftime("%Y-%m-%dT%H:%M:%SZ")),
        ]
        cur.executemany(
            """
            INSERT INTO payments (
                member_id, paid_jalali, amount_toman, method, discount_toman, debt_toman,
                missed_sessions, note, created_utc
            ) VALUES (?,?,?,?,?,?,?,?,?)
            """,
            seed_payments,
        )

        # Create 84 lockers using EXACT 6-board topology
        now_t = now_tehran()
        for num in range(1, 85):
            board_ip, port = board_for_locker(num)
            state = "available"
            is_enabled = 1
            member_id = None
            member_name = ""
            entered_at = "—"
            exited_at = "—"
            entered_at_utc = None
            reserved_for = ""

            if num == 7:
                state, reserved_for = "reserved", "امیرحسین رضایی"
            elif num == 12:
                state, reserved_for = "reserved", "سعید جلالی"
            elif num == 21:
                state, reserved_for = "reserved", "رضا شریفی"
            elif num in (3, 15, 28, 42):
                m_map = {3: (2, "محمدمهدی کریمی", 35), 15: (6, "مهدی افشاری", 65), 28: (10, "فرهاد مرادی", 20), 42: (12, "آرش قاسمی", 95)}
                mid, mname, mins = m_map[num]
                state = "occupied"
                member_id, member_name = mid, mname
                entered_at = fmt_tehran_hm(now_t - timedelta(minutes=mins))
                entered_at_utc = (now_u - timedelta(minutes=mins)).strftime("%Y-%m-%dT%H:%M:%SZ")
            elif num == 19:
                state = "overdue"
                member_id, member_name = 11, "یاسین حیدری"
                entered_at = fmt_tehran_hm(now_t - timedelta(hours=5, minutes=15))
                entered_at_utc = (now_u - timedelta(hours=5, minutes=15)).strftime("%Y-%m-%dT%H:%M:%SZ")
            elif num in (83, 84):
                state = "disabled"
                is_enabled = 0

            cur.execute(
                """
                INSERT INTO lockers (
                    number, board_ip, port, state, is_enabled, member_id,
                    member_name, entered_at, exited_at, entered_at_utc, reserved_for
                ) VALUES (?,?,?,?,?,?,?,?,?,?,?)
                """,
                (num, board_ip, port, state, is_enabled, member_id, member_name, entered_at, exited_at, entered_at_utc, reserved_for),
            )

        for mid, mname, lnum, mins in [
            (2, "محمدمهدی کریمی", 3, 35),
            (6, "مهدی افشاری", 15, 65),
            (10, "فرهاد مرادی", 28, 20),
            (12, "آرش قاسمی", 42, 95),
            (11, "یاسین حیدری", 19, 315),
        ]:
            cur.execute(
                "INSERT INTO checkins (member_id, member_name, locker_number, direction, terminal, time_label, created_utc) VALUES (?,?,?,?,?,?,?)",
                (mid, mname, lnum, "in", ".101", fmt_tehran_hm(now_t - timedelta(minutes=mins)), (now_u - timedelta(minutes=mins)).strftime("%Y-%m-%dT%H:%M:%SZ")),
            )

        cur.execute(
            "INSERT INTO backups (file_name, created_jalali, size_kb, sha256_short, verified) VALUES (?,?,?,?,?)",
            ("ClubOS_Virtual_2026-12-19_Auto.bak", "۱۴۰۵/۰۹/۲۸ - ۱۴:۰۰", 248, "9f4c2a1b8e7d", 1),
        )
        self.conn.commit()

    def purge_expired_trash(self) -> int:
        with LOCK:
            cutoff = (now_utc() - timedelta(days=TRASH_RETENTION_DAYS)).strftime("%Y-%m-%dT%H:%M:%SZ")
            cur = self.conn.cursor()
            cur.execute("DELETE FROM members WHERE deleted_at_utc IS NOT NULL AND deleted_at_utc <= ?", (cutoff,))
            purged = cur.rowcount
            self.conn.commit()
            if purged:
                self.add_log(f"پاکسازی خودکار سطل آشغال: {purged} پرونده قدیمی‌تر از ۳۰ روز حذف دائمی شد.")
            return purged

    def _row_to_member(self, row: sqlite3.Row) -> dict:
        fps = json.loads(row["fingerprint_ids"] or "[]")
        deleted_at = row["deleted_at_utc"]
        days_left = None
        if deleted_at:
            try:
                dt = datetime.strptime(deleted_at, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
                elapsed = (now_utc() - dt).days
                days_left = max(0, TRASH_RETENTION_DAYS - elapsed)
            except Exception:
                days_left = TRASH_RETENTION_DAYS
        return {
            "id": row["id"],
            "memberCode": row["member_code"],
            "fullName": row["full_name"],
            "phone": row["phone"],
            "nationalCode": row["national_code"],
            "gender": row["gender"],
            "planName": row["plan_name"],
            "sessionsLeft": row["sessions_left"],
            "sessionsTotal": row["sessions_total"],
            "expiryShamsi": row["expiry_shamsi"],
            "status": row["status"],
            "hasInsurance": bool(row["has_insurance"]),
            "insuranceExpiry": row["insurance_expiry"],
            "paidToman": row["paid_toman"],
            "debtToman": row["debt_toman"],
            "discountToman": row["discount_toman"],
            "graceDays": row["grace_days"],
            "fingerprints": len(fps),
            "fingerprintIds": fps,
            "cardNumber": row["card_number"],
            "reservedLocker": row["reserved_locker"],
            "deletedAtUtc": deleted_at,
            "trashDaysRemaining": days_left,
        }

    def _row_to_locker(self, row: sqlite3.Row) -> dict:
        return {
            "number": row["number"],
            "boardIp": row["board_ip"],
            "port": row["port"],
            "state": row["state"],
            "isEnabled": bool(row["is_enabled"]),
            "memberId": row["member_id"],
            "memberName": row["member_name"] or "",
            "enteredAt": row["entered_at"] or "—",
            "exitedAt": row["exited_at"] or "—",
            "enteredAtUtc": row["entered_at_utc"],
            "exitedAtUtc": row["exited_at_utc"],
            "reservedFor": row["reserved_for"] or "",
        }

    def get_bootstrap(self) -> dict:
        with LOCK:
            self.purge_expired_trash()
            cur = self.conn.cursor()
            members = [self._row_to_member(r) for r in cur.execute("SELECT * FROM members WHERE deleted_at_utc IS NULL ORDER BY id DESC").fetchall()]
            trash = [self._row_to_member(r) for r in cur.execute("SELECT * FROM members WHERE deleted_at_utc IS NOT NULL ORDER BY deleted_at_utc DESC").fetchall()]
            lockers = [self._row_to_locker(r) for r in cur.execute("SELECT * FROM lockers ORDER BY number ASC").fetchall()]
            backups = [
                {
                    "fileName": r["file_name"],
                    "createdJalali": r["created_jalali"],
                    "sizeKb": r["size_kb"],
                    "sha256Short": r["sha256_short"],
                    "verified": bool(r["verified"]),
                }
                for r in cur.execute("SELECT * FROM backups ORDER BY id DESC").fetchall()
            ]
            today_checkins = cur.execute("SELECT COUNT(*) FROM checkins").fetchone()[0]
            occupied = sum(1 for l in lockers if l["state"] in ("occupied", "overdue"))
            overdue = sum(1 for l in lockers if l["state"] == "overdue")
            active_members = sum(1 for m in members if m["status"] != "expired")
            today_rev = sum(m["paidToman"] for m in members[:4])

            return {
                "virtualMode": True,
                "summary": {
                    "todayCheckins": today_checkins,
                    "activeMembers": active_members,
                    "occupiedLockers": occupied,
                    "overdueLockers": overdue,
                    "todayRevenueToman": today_rev,
                    "trashCount": len(trash),
                    "undoDepth": len(self.undo_stack),
                    "undoLimit": UNDO_LIMIT,
                },
                "hardwareStatus": {
                    "allowNonLoopbackHardware": False,
                    "useCustomBuzzerFrames": False,
                    "localBindIp": "127.0.0.1",
                    "listenerRunning": True,
                    "onlineBoardsCount": 6,
                    "totalBoardsCount": 6,
                    "onlineDevicesCount": 8,
                    "totalDevicesCount": 8,
                },
                "members": members,
                "trash": trash,
                "lockers": lockers,
                "backups": backups,
                "settings": self.settings,
                "todayCheckins": today_checkins,
                "logs": self.logs[:25],
            }

    def search_global(self, query: str) -> dict:
        nq = normalize_fa(query)
        with LOCK:
            cur = self.conn.cursor()
            members = [self._row_to_member(r) for r in cur.execute("SELECT * FROM members WHERE deleted_at_utc IS NULL").fetchall()]
            lockers = [self._row_to_locker(r) for r in cur.execute("SELECT * FROM lockers ORDER BY number ASC").fetchall()]
        if not nq:
            return {"ok": True, "query": query, "members": [], "lockers": []}
        matched_members = []
        for m in members:
            haystack = " ".join([
                normalize_fa(m["fullName"]),
                normalize_fa(m["phone"]),
                normalize_fa(m["nationalCode"]),
                normalize_fa(m["memberCode"]),
                str(m["reservedLocker"] or ""),
            ])
            if nq in haystack:
                matched_members.append(m)
        matched_lockers = []
        for l in lockers:
            if nq == str(l["number"]) or (l["memberName"] and nq in normalize_fa(l["memberName"])) or (l["reservedFor"] and nq in normalize_fa(l["reservedFor"])):
                matched_lockers.append(l)
        return {"ok": True, "query": query, "normalizedQuery": nq, "members": matched_members, "lockers": matched_lockers}

    def get_reports(self, period: str = "Last30Days") -> dict:
        with LOCK:
            cur = self.conn.cursor()
            members = [self._row_to_member(r) for r in cur.execute("SELECT * FROM members WHERE deleted_at_utc IS NULL").fetchall()]
            lockers = [self._row_to_locker(r) for r in cur.execute("SELECT * FROM lockers").fetchall()]
            payments = cur.execute("SELECT * FROM payments").fetchall()
            total_rev = sum(m["paidToman"] for m in members)
            total_disc = sum(m["discountToman"] for m in members)
            total_debt = sum(m["debtToman"] for m in members)
            active_cnt = sum(1 for m in members if m["status"] == "active")
            expiring_cnt = sum(1 for m in members if m["status"] == "expiring")
            expired_cnt = sum(1 for m in members if m["status"] == "expired")
            ins_active = sum(1 for m in members if m["hasInsurance"])
            ins_missing = len(members) - ins_active
            daily_cnt = sum(1 for m in members if "هر روز" in m["planName"])
            three_cnt = len(members) - daily_cnt
            occ_cnt = sum(1 for l in lockers if l["state"] in ("occupied", "overdue"))
            res_cnt = sum(1 for l in lockers if l["state"] == "reserved")
            dis_cnt = sum(1 for l in lockers if l["state"] == "disabled")
            n = max(1, len(members))

            pos_sum = sum(p["amount_toman"] for p in payments if p["method"] == "pos") or int(total_rev * 0.72)
            c2c_sum = sum(p["amount_toman"] for p in payments if p["method"] == "card_to_card") or int(total_rev * 0.21)
            cash_sum = sum(p["amount_toman"] for p in payments if p["method"] == "cash") or int(total_rev * 0.07)
            pay_tot = max(1, pos_sum + c2c_sum + cash_sum)

            attention = []
            for m in members:
                if m["status"] == "expired":
                    attention.append({
                        "memberId": m["id"],
                        "fullName": m["fullName"],
                        "memberCode": m["memberCode"],
                        "issueLabel": "اشتراک منقضی",
                        "issueDetail": f"بدهی: {m['debtToman']:,} تومان",
                        "isCritical": True,
                    })
                elif m["debtToman"] > 0:
                    attention.append({
                        "memberId": m["id"],
                        "fullName": m["fullName"],
                        "memberCode": m["memberCode"],
                        "issueLabel": "مانده بدهی",
                        "issueDetail": f"{m['debtToman']:,} تومان تسویه‌نشده",
                        "isCritical": False,
                    })

            return {
                "period": period,
                "hasData": True,
                "totalRevenueToman": total_rev,
                "totalDiscountToman": total_disc,
                "totalDebtToman": total_debt,
                "totalAttendances": 148 if period == "Last30Days" else 612,
                "averageDailyAttendances": 18,
                "peakHourLabel": "۱۸:۰۰ تا ۲۰:۰۰",
                "activeMembersCount": active_cnt,
                "expiringSoonCount": expiring_cnt,
                "unsettledGraceCount": sum(1 for m in members if m["graceDays"] > 0),
                "activeInsuranceCount": ins_active,
                "expiredOrMissingInsuranceCount": ins_missing,
                "reservedLockersCount": res_cnt,
                "disabledLockersCount": dis_cnt,
                "lockerUtilizationPercent": round((occ_cnt / 84) * 100, 1),
                "shiftDrawer": {
                    "posToman": pos_sum,
                    "cardToCardToman": c2c_sum,
                    "cashToman": cash_sum,
                    "discountToman": total_disc,
                    "debtToman": total_debt,
                    "closuresCount": len(self.shift_closures),
                },
                "revenueTrend": [
                    {"label": "هفته ۱", "revenueToman": 6200000, "formattedValue": "۶٬۲۰۰٬۰۰۰"},
                    {"label": "هفته ۲", "revenueToman": 7450000, "formattedValue": "۷٬۴۵۰٬۰۰۰"},
                    {"label": "هفته ۳", "revenueToman": 6800000, "formattedValue": "۶٬۸۰۰٬۰۰۰"},
                    {"label": "هفته ۴", "revenueToman": max(total_rev - 20450000, 7100000), "formattedValue": "۷٬۱۰۰٬۰۰۰"},
                ],
                "hourlyTraffic": [
                    {"hour": "۰۸", "visits": 8},
                    {"hour": "۱۰", "visits": 12},
                    {"hour": "۱۲", "visits": 9},
                    {"hour": "۱۵", "visits": 14},
                    {"hour": "۱۷", "visits": 24},
                    {"hour": "۱۹", "visits": 31},
                    {"hour": "۲۱", "visits": 19},
                ],
                "paymentMethodSlices": [
                    {"name": "کارت‌خوان", "value": pos_sum, "percent": round(pos_sum * 100 / pay_tot), "color": "#22c55e"},
                    {"name": "کارت‌به‌کارت", "value": c2c_sum, "percent": round(c2c_sum * 100 / pay_tot), "color": "#38bdf8"},
                    {"name": "نقدی", "value": cash_sum, "percent": round(cash_sum * 100 / pay_tot), "color": "#f59e0b"},
                ],
                "memberStatusSlices": [
                    {"name": "فعال", "value": active_cnt, "percent": round(active_cnt * 100 / n), "color": "#22c55e"},
                    {"name": "رو به اتمام", "value": expiring_cnt, "percent": round(expiring_cnt * 100 / n), "color": "#f59e0b"},
                    {"name": "منقضی", "value": expired_cnt, "percent": round(expired_cnt * 100 / n), "color": "#ef4444"},
                ],
                "insuranceStatusSlices": [
                    {"name": "دارای بیمه معتبر", "value": ins_active, "percent": round(ins_active * 100 / n), "color": "#10b981"},
                    {"name": "بدون بیمه / منقضی", "value": ins_missing, "percent": round(ins_missing * 100 / n), "color": "#ef4444"},
                ],
                "sportPlanSlices": [
                    {"name": "بدنسازی هر روز", "value": daily_cnt, "percent": round(daily_cnt * 100 / n), "color": "#f97316"},
                    {"name": "بدنسازی ۳ روز در هفته", "value": three_cnt, "percent": round(three_cnt * 100 / n), "color": "#6366f1"},
                ],
                "attentionMembers": attention,
            }

    def export_members_csv_bom(self) -> bytes:
        with LOCK:
            members = [self._row_to_member(r) for r in self.conn.execute("SELECT * FROM members WHERE deleted_at_utc IS NULL ORDER BY id ASC").fetchall()]
        buf = io.StringIO()
        writer = csv.writer(buf)
        writer.writerow(["کد عضویت", "نام کامل", "موبایل", "کد ملی", "رشته", "جلسات مانده", "وضعیت", "پرداختی (تومان)", "بدهی (تومان)", "تخفیف (تومان)", "بیمه"])
        for m in members:
            writer.writerow([
                m["memberCode"], m["fullName"], m["phone"], m["nationalCode"],
                m["planName"], m["sessionsLeft"], m["status"],
                m["paidToman"], m["debtToman"], m["discountToman"],
                "دارد" if m["hasInsurance"] else "ندارد",
            ])
        return ("\ufeff" + buf.getvalue()).encode("utf-8")

    def simulate_fingerprint_scan(self, member_id: int | None = None, terminal: str = ".101", unknown_fp: str | None = None) -> dict:
        with LOCK:
            cur = self.conn.cursor()
            if unknown_fp:
                self.live_checkin = {
                    "visible": True,
                    "allowed": False,
                    "unknownFingerprint": True,
                    "rawFingerprintCode": str(unknown_fp),
                    "terminal": terminal,
                    "cardTone": "blue" if terminal == ".102" else "amber",
                    "reason": f"اثرانگشت ناشناس (FP={unknown_fp}) روی ترمینال {terminal} — آماده اتصال سریع به عضو",
                    "timestamp": fmt_tehran_hms(),
                }
                self.add_log(f"اسکن ناشناس روی ترمینال {terminal}: FP={unknown_fp}")
                return {"ok": True, "checkin": self.live_checkin}

            if member_id:
                row = cur.execute("SELECT * FROM members WHERE id = ? AND deleted_at_utc IS NULL", (member_id,)).fetchone()
            else:
                row = cur.execute("SELECT * FROM members WHERE deleted_at_utc IS NULL ORDER BY RANDOM() LIMIT 1").fetchone()
            if not row:
                return {"ok": False, "message": "عضوی یافت نشد"}
            m = self._row_to_member(row)

            # Terminal .102 is locker-only re-open (NO session deduction, NO duplicate check-in)
            if terminal == ".102":
                active_l = cur.execute("SELECT number FROM lockers WHERE member_id = ? AND state IN ('occupied','overdue') LIMIT 1", (m["id"],)).fetchone()
                locker_num = active_l["number"] if active_l else m["reservedLocker"]
                self.live_checkin = {
                    "visible": True,
                    "allowed": locker_num is not None,
                    "terminal": ".102",
                    "mode": "locker_reopen",
                    "cardTone": "blue",
                    "sessionDeducted": False,
                    "memberId": m["id"],
                    "fullName": m["fullName"],
                    "memberCode": m["memberCode"],
                    "planName": m["planName"],
                    "sessionsRemaining": m["sessionsLeft"],
                    "expiryShamsi": m["expiryShamsi"],
                    "lockerNumber": locker_num,
                    "debtToman": m["debtToman"],
                    "hasInsurance": m["hasInsurance"],
                    "reason": f"بازگشایی مجدد کمد {locker_num} از ترمینال .102 (بدون کسر جلسه)" if locker_num else "کمد فعالی برای این عضو یافت نشد",
                    "timestamp": fmt_tehran_hms(),
                }
                self.add_log(f"ترمینال .102 (فقط-کمد): {m['fullName']} -> کمد {locker_num or '—'} (بدون کسر جلسه)")
                return {"ok": True, "checkin": self.live_checkin}

            # Terminal .101 (Gate entry)
            allowed = m["status"] != "expired"
            locker_num = m["reservedLocker"]
            if allowed and not locker_num:
                free = cur.execute("SELECT number FROM lockers WHERE state = 'available' AND is_enabled = 1 ORDER BY number ASC LIMIT 1").fetchone()
                if free:
                    locker_num = free["number"]
                    cur.execute(
                        "UPDATE lockers SET state='occupied', member_id=?, member_name=?, entered_at=?, entered_at_utc=? WHERE number=?",
                        (m["id"], m["fullName"], fmt_tehran_hm(), now_utc_iso(), locker_num),
                    )
                    cur.execute(
                        "INSERT INTO checkins (member_id, member_name, locker_number, direction, terminal, time_label, created_utc) VALUES (?,?,?,?,?,?,?)",
                        (m["id"], m["fullName"], locker_num, "in", ".101", fmt_tehran_hm(), now_utc_iso()),
                    )
                    self.conn.commit()
            tone = "red" if not allowed else ("yellow" if (m["status"] == "expiring" or m["debtToman"] > 0) else "green")
            self.live_checkin = {
                "visible": True,
                "allowed": allowed,
                "terminal": ".101",
                "mode": "gate_entry",
                "cardTone": tone,
                "memberId": m["id"],
                "fullName": m["fullName"],
                "memberCode": m["memberCode"],
                "planName": m["planName"],
                "sessionsRemaining": m["sessionsLeft"],
                "expiryShamsi": m["expiryShamsi"],
                "lockerNumber": locker_num,
                "debtToman": m["debtToman"],
                "hasInsurance": m["hasInsurance"],
                "reason": "ورود مجاز (شبیه‌ساز مجازی)" if allowed else "اعتبار اشتراک به پایان رسیده است",
                "timestamp": fmt_tehran_hms(),
            }
            self.add_log(f"شبیه‌سازی اثرانگشت (.101): {m['fullName']} -> {'ورود مجاز' if allowed else 'رد شد'} (کمد {locker_num or '—'})")
            return {"ok": True, "checkin": self.live_checkin}

    def get_diagnostics(self) -> dict:
        return {
            "ok": True,
            "allowNonLoopbackHardware": False,
            "useCustomBuzzerFrames": False,
            "mode": "virtual-loopback",
            "boards": [
                {
                    "ip": ip,
                    "online": True,
                    "latencyMs": 4 + i,
                    "startLocker": start,
                    "endLocker": end,
                    "lockersCount": (end - start) + 1,
                    "virtual": True,
                }
                for i, (ip, start, end) in enumerate(BOARD_TOPOLOGY)
            ],
            "terminals": [
                {"ip": "127.0.0.1:43101", "logicalIp": "192.168.1.101", "port": 43101, "role": "gate_entry", "name": "ترمینال مجازی گیت ورود/خروج (.101)", "online": True},
                {"ip": "127.0.0.1:43102", "logicalIp": "192.168.1.102", "port": 43102, "role": "locker_only", "name": "ترمینال مجازی فقط-کمد (.102)", "online": True},
            ],
        }

    def call_mcp_tool(self, tool_name: str, args: dict) -> dict:
        if tool_name == "clubos_get_dashboard":
            return self.get_bootstrap()["summary"]
        if tool_name == "clubos_list_members":
            q = args.get("query", "")
            return self.search_global(q)["members"] if q else self.get_bootstrap()["members"]
        if tool_name == "clubos_get_reports":
            return self.get_reports(args.get("period", "Last30Days"))
        if tool_name == "clubos_hardware_diagnostics":
            return self.get_diagnostics()
        if tool_name == "clubos_simulate_fingerprint":
            return self.simulate_fingerprint_scan(
                member_id=args.get("memberId"),
                terminal=args.get("terminal", ".101"),
                unknown_fp=args.get("unknownFp"),
            )
        if tool_name == "clubos_create_backup":
            ts = now_tehran().strftime("%Y-%m-%d_%H%M%S")
            fname = f"ClubOS_Virtual_{ts}.bak"
            sha = hashlib.sha256(fname.encode()).hexdigest()[:12]
            with LOCK:
                self.conn.execute(
                    "INSERT INTO backups (file_name, created_jalali, size_kb, sha256_short, verified) VALUES (?,?,?,?,1)",
                    (fname, f"۱۴۰۵/۰۹/۲۹ - {fmt_tehran_hm()}", 256, sha),
                )
                self.conn.commit()
            return {"ok": True, "fileName": fname, "sha256": sha}
        if tool_name == "clubos_open_locker":
            num = int(args.get("lockerNumber", 1))
            self.add_log(f"[MCP مجازی] فرمان باز کردن کمد {num} اجرا شد.")
            return {"ok": True, "lockerNumber": num, "message": f"کمد {num} باز شد."}
        if tool_name == "clubos_checkin_locker":
            num = int(args.get("lockerNumber", 1))
            mname = args.get("memberName", "عضو MCP")
            mid = args.get("memberId")
            with LOCK:
                self.conn.execute(
                    "UPDATE lockers SET state='occupied', member_id=?, member_name=?, entered_at=?, entered_at_utc=? WHERE number=?",
                    (mid, mname, fmt_tehran_hm(), now_utc_iso(), num),
                )
                self.conn.commit()
            return {"ok": True, "lockerNumber": num, "memberName": mname}
        if tool_name == "clubos_checkout_locker":
            num = int(args.get("lockerNumber", 1))
            with LOCK:
                self.conn.execute(
                    "UPDATE lockers SET state='available', member_id=NULL, member_name='', exited_at=?, exited_at_utc=? WHERE number=?",
                    (fmt_tehran_hm(), now_utc_iso(), num),
                )
                self.conn.commit()
            return {"ok": True, "lockerNumber": num}
        if tool_name == "clubos_settle_debt":
            mid = int(args.get("memberId", 1))
            with LOCK:
                self.conn.execute("UPDATE members SET paid_toman=paid_toman+debt_toman, debt_toman=0 WHERE id=?", (mid,))
                self.conn.commit()
            return {"ok": True, "memberId": mid}
        if tool_name == "clubos_grant_grace":
            mid = int(args.get("memberId", 1))
            days = int(args.get("days", 1))
            with LOCK:
                self.conn.execute("UPDATE members SET grace_days=grace_days+?, status='expiring' WHERE id=?", (days, mid))
                self.conn.commit()
            return {"ok": True, "memberId": mid, "days": days}
        if tool_name == "clubos_register_member":
            full_name = args.get("fullName", "عضو جدید MCP")
            with LOCK:
                cur = self.conn.cursor()
                code = str(1000 + cur.execute("SELECT COUNT(*) FROM members").fetchone()[0] + 1)
                cur.execute(
                    "INSERT INTO members (member_code, full_name, phone, plan_name) VALUES (?,?,?,?)",
                    (code, full_name, args.get("phone", ""), args.get("planName", "بدنسازی هر روز")),
                )
                new_id = cur.lastrowid
                self.conn.commit()
            return {"ok": True, "id": new_id, "memberCode": code}
        return {"ok": False, "error": f"Unknown tool: {tool_name}"}


def make_handler(state: VirtualClubState, web_root: Path, port: int = 43880):
    allowed_hosts = {f"127.0.0.1:{port}", f"localhost:{port}"}
    allowed_origins = {f"http://127.0.0.1:{port}", f"http://localhost:{port}"}

    class ClubOSVirtualHandler(BaseHTTPRequestHandler):
        def log_message(self, format, *args):
            pass

        def _check_host_and_origin(self) -> tuple[bool, int, str]:
            host = (self.headers.get("Host") or "").strip().lower()
            if host not in allowed_hosts:
                return False, 403, "Forbidden Host header."
            origin = (self.headers.get("Origin") or "").strip()
            if origin and origin.lower() not in allowed_origins:
                return False, 403, "Forbidden Origin header."
            return True, 200, ""

        def _is_authorized(self) -> bool:
            ui_tok = (self.headers.get("X-ClubOS-Token") or "").strip()
            if ui_tok and hmac.compare_digest(ui_tok, state.session_token):
                return True
            auth = (self.headers.get("Authorization") or "").strip()
            if auth.lower().startswith("bearer "):
                bearer = auth[7:].strip()
                if hmac.compare_digest(bearer, state.mcp_token):
                    return True
            mcp_tok = (self.headers.get("X-MCP-Token") or "").strip()
            if mcp_tok and hmac.compare_digest(mcp_tok, state.mcp_token):
                return True
            return False

        def _send_json(self, payload: dict | list, status: int = 200):
            body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
            self.send_response(status)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.send_header("X-Content-Type-Options", "nosniff")
            self.send_header("X-Frame-Options", "DENY")
            origin = (self.headers.get("Origin") or "").strip()
            if origin and origin.lower() in allowed_origins:
                self.send_header("Access-Control-Allow-Origin", origin)
                self.send_header("Vary", "Origin")
            self.send_header("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS")
            self.send_header("Access-Control-Allow-Headers", "Content-Type, Authorization, X-ClubOS-Token, X-MCP-Token")
            self.end_headers()
            self.wfile.write(body)

        def _read_json(self) -> dict:
            length = int(self.headers.get("Content-Length", "0") or "0")
            if length <= 0:
                return {}
            raw = self.rfile.read(length).decode("utf-8", errors="replace")
            try:
                return json.loads(raw) if raw else {}
            except Exception:
                return {}

        def do_OPTIONS(self):
            ok, code, msg = self._check_host_and_origin()
            if not ok:
                return self._send_json({"ok": False, "error": msg}, code)
            self.send_response(204)
            origin = (self.headers.get("Origin") or "").strip()
            if origin and origin.lower() in allowed_origins:
                self.send_header("Access-Control-Allow-Origin", origin)
                self.send_header("Vary", "Origin")
            self.send_header("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS")
            self.send_header("Access-Control-Allow-Headers", "Content-Type, Authorization, X-ClubOS-Token, X-MCP-Token")
            self.end_headers()

        def do_GET(self):
            ok, code, msg = self._check_host_and_origin()
            if not ok:
                return self._send_json({"ok": False, "error": msg}, code)
            parsed = urlparse(self.path)
            path = parsed.path
            qs = parse_qs(parsed.query)

            if path == "/health":
                return self._send_json({"status": "ok", "version": "4.0.0-virtual", "virtualMode": True})

            if path.startswith("/api/") and not self._is_authorized():
                return self._send_json({"ok": False, "error": "Unauthorized. Missing or invalid X-ClubOS-Token."}, 401)

            if path == "/api/bootstrap":
                return self._send_json(state.get_bootstrap())

            if path == "/api/virtual/status":
                return self._send_json({
                    "ok": True,
                    "mode": "virtual-sandbox",
                    "tehranTime": fmt_tehran_hms(),
                    "webRoot": str(web_root),
                    "dbPath": str(state.db_path),
                    "liveHardwareBlocked": True,
                    "allowNonLoopbackHardware": False,
                    "useCustomBuzzerFrames": False,
                })

            if path == "/api/search":
                q = qs.get("q", [""])[0]
                return self._send_json(state.search_global(q))

            if path == "/api/checkin/live":
                return self._send_json(state.live_checkin or {"visible": False})

            if path == "/api/reports":
                period = qs.get("period", ["Last30Days"])[0]
                return self._send_json(state.get_reports(period))

            if path == "/api/reports/export.csv":
                data = state.export_members_csv_bom()
                self.send_response(200)
                self.send_header("Content-Type", "text/csv; charset=utf-8")
                self.send_header("Content-Disposition", 'attachment; filename="clubos_members_fa.csv"')
                self.send_header("Content-Length", str(len(data)))
                self.send_header("Access-Control-Allow-Origin", "*")
                self.end_headers()
                self.wfile.write(data)
                return

            if path == "/api/members/trash":
                purged = state.purge_expired_trash()
                with LOCK:
                    items = [
                        state._row_to_member(r)
                        for r in state.conn.execute("SELECT * FROM members WHERE deleted_at_utc IS NOT NULL ORDER BY deleted_at_utc DESC").fetchall()
                    ]
                return self._send_json({"ok": True, "retentionDays": TRASH_RETENTION_DAYS, "autoPurged": purged, "items": items})

            if path == "/api/lockers/long-occupied":
                hours = int(qs.get("hours", ["4"])[0] or "4")
                with LOCK:
                    rows = state.conn.execute("SELECT * FROM lockers WHERE state IN ('occupied','overdue')").fetchall()
                now_u = now_utc()
                today_tehran = now_u.astimezone(TEHRAN_TZ).date()
                items = []
                for r in rows:
                    if not r["entered_at_utc"]:
                        continue
                    try:
                        dt = datetime.strptime(r["entered_at_utc"], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
                    except Exception:
                        continue
                    if dt.astimezone(TEHRAN_TZ).date() != today_tehran:
                        continue
                    h_occ = round(max(0.0, (now_u - dt).total_seconds() / 3600.0), 2)
                    if h_occ >= hours:
                        items.append({
                            "number": r["number"],
                            "memberName": r["member_name"],
                            "enteredAt": r["entered_at"],
                            "enteredAtUtc": r["entered_at_utc"],
                            "hoursOccupied": h_occ,
                        })
                items.sort(key=lambda x: (-x["hoursOccupied"], x["number"]))
                return self._send_json({"ok": True, "hours": hours, "lockers": items})

            m_file = re.match(r"^/api/members/(\d+)/file$", path)
            if m_file:
                mid = int(m_file.group(1))
                with LOCK:
                    row = state.conn.execute("SELECT * FROM members WHERE id = ?", (mid,)).fetchone()
                    if not row:
                        return self._send_json({"ok": False, "message": "عضو یافت نشد"}, 404)
                    member = state._row_to_member(row)
                    chks = [
                        {"time": c["time_label"], "lockerNumber": c["locker_number"], "direction": c["direction"], "terminal": c["terminal"]}
                        for c in state.conn.execute("SELECT * FROM checkins WHERE member_id = ? ORDER BY id DESC LIMIT 20", (mid,)).fetchall()
                    ]
                    pays = [
                        {
                            "id": p["id"],
                            "paidJalali": p["paid_jalali"],
                            "amountToman": p["amount_toman"],
                            "method": p["method"],
                            "discountToman": p["discount_toman"],
                            "debtToman": p["debt_toman"],
                            "missedSessions": p["missed_sessions"],
                            "note": p["note"],
                        }
                        for p in state.conn.execute("SELECT * FROM payments WHERE member_id = ? ORDER BY id DESC", (mid,)).fetchall()
                    ]
                return self._send_json({"ok": True, "member": member, "checkins": chks, "payments": pays})

            if path == "/api/hardware/diagnostics":
                return self._send_json(state.get_diagnostics())

            if path == "/api/hardware/auto-setup/status":
                return self._send_json({
                    "ok": True,
                    "configured": True,
                    "virtualMode": True,
                    "localBindIp": "127.0.0.1",
                    "allowNonLoopbackHardware": False,
                    "useCustomBuzzerFrames": False,
                    "listenerRunning": True,
                    "firewallRuleReady": True,
                    "onlineBoardsCount": 6,
                    "totalBoardsCount": 6,
                    "message": "حالت مجازی فعال است — ۶ برد مجازی و ۲ ترمینال آماده پاسخ‌گویی روی 127.0.0.1",
                })

            if path == "/api/live-test/status":
                return self._send_json({
                    "ok": True,
                    "connected": state.live_test_connected,
                    "targetIp": state.live_test_ip,
                    "virtualMode": True,
                    "message": "اتصال تست مجازی آماده است" if state.live_test_connected else "حالت ایزوله مجازی (Loopback Only)",
                })

            if path == "/api/mcp/info":
                return self._send_json({
                    "ok": True,
                    "endpoint": f"http://127.0.0.1:{port}/mcp",
                    "protocol": "JSON-RPC 2.0 (MCP)",
                    "virtualMode": True,
                    "requireAuthToken": True,
                    "tokenProtected": True,
                    "tokenPreview": f"{state.mcp_token[:10]}...{state.mcp_token[-4:]}",
                    "toolsCount": len(MCP_TOOL_DEFS),
                    "tools": [t["name"] for t in MCP_TOOL_DEFS],
                })

            if path == "/api/assistant/settings":
                return self._send_json({"ok": True, **state.assistant_settings})

            if path == "/api/update/check":
                # Q03: Unsigned auto-updater disabled
                return self._send_json({
                    "ok": True,
                    "currentVersion": "4.0.0-virtual",
                    "autoApplyDisabled": True,
                    "updateAvailable": False,
                    "message": "آپدیت خودکار بی‌امضا طبق سیاست امنیتی Q03 غیرفعال است.",
                })

            # Q08: Active shift operator & persistent AuditLog
            if path == "/api/operator/current":
                return self._send_json({
                    "ok": True,
                    "operatorName": state.active_operator,
                    "role": state.active_operator_role,
                })

            if path == "/api/audit-logs":
                lim = min(200, max(1, int((qs.get("limit") or ["50"])[0])))
                with LOCK:
                    rows = state.conn.execute(
                        "SELECT id, category, action, actor, details, created_tehran FROM audit_logs ORDER BY id DESC LIMIT ?",
                        (lim,),
                    ).fetchall()
                return self._send_json({
                    "ok": True,
                    "logs": [dict(r) for r in rows],
                })

            # Q21: Smart Spaced Next Locker
            if path == "/api/lockers/smart-next":
                rec = state.select_spaced_next_locker()
                return self._send_json({
                    "ok": rec is not None,
                    "recommendedLockerNumber": rec,
                    "strategy": "max_min_distance_spacing",
                })

            # Q21: Smart Plan Upgrade Recommendation per Member
            m_plan_rec = re.match(r"^/api/members/(\d+)/plan-recommendation$", path)
            if m_plan_rec:
                mid = int(m_plan_rec.group(1))
                with LOCK:
                    row = state.conn.execute("SELECT * FROM members WHERE id = ?", (mid,)).fetchone()
                if not row:
                    return self._send_json({"ok": False, "message": "عضو یافت نشد"}, 404)
                plan_name = row["plan_name"] or ""
                sess_total = int(row["sessions_total"] or 12)
                sess_left = int(row["sessions_left"] or 0)
                used_ratio = (sess_total - sess_left) / max(1, sess_total)
                should_upgrade = (sess_total <= 12) and (used_ratio >= 0.75)
                return self._send_json({
                    "ok": True,
                    "memberId": mid,
                    "currentPlan": plan_name,
                    "sessionsUsed": sess_total - sess_left,
                    "sessionsTotal": sess_total,
                    "recommendUpgrade": should_upgrade,
                    "recommendedPlan": "بدنسازی هر روز (۲۶ جلسه)" if should_upgrade else plan_name,
                    "perSessionSavingsPercent": 42 if should_upgrade else 0,
                    "reason": "مصرف بالای جلسات پلن ۱۲جلسه‌ای — ارتقا به پلن ۲۶جلسه‌ای هزینه هر جلسه را ۴۲٪ کاهش می‌دهد." if should_upgrade else "پلن فعلی متناسب با الگوی مصرف عضو است.",
                })

            # Q22: Nightly Owner Report (22:30 Tehran) + Anti-Fraud Anomaly Radar
            if path == "/api/reports/nightly-owner":
                boot = state.get_bootstrap()
                rep_data = state.get_reports("Last30Days")
                drawer = rep_data["shiftDrawer"]
                total_debt = sum(int(m.get("debtToman", 0)) for m in boot["members"])
                total_disc = sum(int(m.get("discountToman", 0)) for m in boot["members"])
                high_disc_members = [m for m in boot["members"] if int(m.get("discountToman", 0)) >= 400000]
                anomalies = []
                if state.manual_locker_opens_today >= 5:
                    anomalies.append({"code": "EXCESSIVE_MANUAL_OPENS", "severity": "high", "message": f"{state.manual_locker_opens_today} بار باز کردن دستی کمد ثبت شده است."})
                if len(high_disc_members) >= 1:
                    anomalies.append({"code": "HIGH_DISCOUNT_DETECTED", "severity": "medium", "message": f"{len(high_disc_members)} مورد تخفیف بالای ۴۰۰ هزار تومان ثبت شده است."})
                if state.shift_closures and state.shift_closures[-1].get("varianceToman", 0) < -50000:
                    anomalies.append({"code": "SHIFT_SHORTAGE", "severity": "high", "message": f"کسری صندوق شیفت به مبلغ {abs(state.shift_closures[-1]['varianceToman']):,} تومان."})
                formatted = "\n".join([
                    f"📊 گزارش شبانه ALPHA FITNESS GYM ({fmt_tehran_hms()})",
                    f"• درآمد کل شیفت: {drawer['posToman'] + drawer['cardToCardToman'] + drawer['cashToman']:,} تومان",
                    f"• مانده بدهی کل: {total_debt:,} تومان | تخفیف کل: {total_disc:,} تومان",
                    f"• بازکردن دستی کمدها: {state.manual_locker_opens_today} بار",
                    f"• هشدارهای رادار ضدتقلب: {len(anomalies)} مورد",
                ])
                return self._send_json({
                    "ok": True,
                    "scheduledHourTehran": "22:30",
                    "activeOperator": state.active_operator,
                    "drawer": drawer,
                    "totalDebtToman": total_debt,
                    "totalDiscountToman": total_disc,
                    "manualLockerOpensToday": state.manual_locker_opens_today,
                    "anomalies": anomalies,
                    "formattedMessage": formatted,
                })

            return self._serve_static(path)

        def do_POST(self):
            ok, code, msg = self._check_host_and_origin()
            if not ok:
                return self._send_json({"ok": False, "error": msg}, code)
            parsed = urlparse(self.path)
            path = parsed.path
            if (path.startswith("/api/") or path == "/mcp") and not self._is_authorized():
                return self._send_json({"ok": False, "error": "Unauthorized. Missing or invalid token."}, 401)
            ctype = (self.headers.get("Content-Type") or "").lower()
            if (path.startswith("/api/") or path == "/mcp") and not ctype.startswith("application/json"):
                return self._send_json({"ok": False, "error": "Content-Type must be application/json."}, 415)
            body = self._read_json()

            if path == "/api/virtual/simulate-scan":
                return self._send_json(
                    state.simulate_fingerprint_scan(
                        member_id=body.get("memberId"),
                        terminal=body.get("terminal", ".101"),
                        unknown_fp=body.get("unknownFp"),
                    )
                )

            if path == "/api/virtual/reset":
                state.reset_db()
                return self._send_json({"ok": True, "message": "محیط مجازی ریست شد."})

            if path == "/api/checkin/dismiss":
                state.live_checkin = None
                return self._send_json({"ok": True})

            # Locker actions
            m_locker = re.match(r"^/api/lockers/(\d+)/(open|checkin|checkout|toggle)$", path)
            if m_locker:
                num = int(m_locker.group(1))
                action = m_locker.group(2)
                with LOCK:
                    cur = state.conn.cursor()
                    row = cur.execute("SELECT * FROM lockers WHERE number = ?", (num,)).fetchone()
                    if not row:
                        return self._send_json({"ok": False, "message": "کمد یافت نشد"}, 404)
                    prev = dict(row)
                    state.push_undo({"type": "locker", "number": num, "prev": prev})
                    if action == "open":
                        board_ip = row["board_ip"]
                        now_ts = time.monotonic()
                        # Q13: Circuit breaker check
                        circuit_until = state.board_circuit_until.get(board_ip, 0.0)
                        if now_ts < circuit_until:
                            wait_s = max(1, int(circuit_until - now_ts))
                            return self._send_json({
                                "ok": False,
                                "wasDebounced": False,
                                "commandOutcome": "CircuitOpen",
                                "message": f"مدار حفاظتی برد {board_ip} به‌دلیل خطاهای متوالی موقتاً باز است (تلاش مجدد تا {wait_s} ثانیه دیگر)."
                            }, 503)
                        # Q13: Honest debounce check (unless explicitly bypassed in test)
                        deb_until = state.locker_debounce_until.get(num, 0.0)
                        if not body.get("bypassDebounce") and now_ts < deb_until:
                            return self._send_json({
                                "ok": False,
                                "wasDebounced": True,
                                "commandOutcome": "Debounced",
                                "message": f"فرمان باز کردن کمد {num} لحظاتی پیش ارسال شده است (محافظت ضدتکرار)."
                            }, 429)
                        # Virtual fault injection hooks for automated QA of Q13
                        if body.get("simulateNoAck"):
                            fails = state.board_failures.get(board_ip, 0) + 1
                            state.board_failures[board_ip] = fails
                            if fails >= 5:
                                state.board_circuit_until[board_ip] = now_ts + 30.0
                            return self._send_json({
                                "ok": False,
                                "wasDebounced": False,
                                "commandOutcome": "NoResponse",
                                "consecutiveFailures": fails,
                                "message": f"برد {board_ip} بدون ارسال تاییدیه (ACK) اتصال را بست؛ لطفاً باز شدن کمد {num} را بررسی کنید."
                            }, 502)
                        if body.get("simulateFailure"):
                            fails = state.board_failures.get(board_ip, 0) + 1
                            state.board_failures[board_ip] = fails
                            if fails >= 5:
                                state.board_circuit_until[board_ip] = now_ts + 30.0
                            return self._send_json({
                                "ok": False,
                                "wasDebounced": False,
                                "commandOutcome": "Timeout",
                                "consecutiveFailures": fails,
                                "message": f"مهلت زمانی ارتباط با برد {board_ip} به پایان رسید."
                            }, 504)
                        state.board_failures[board_ip] = 0
                        state.board_circuit_until.pop(board_ip, None)
                        state.locker_debounce_until[num] = now_ts + 1.5
                        state.manual_locker_opens_today += 1
                        state.write_audit("Locker", "ManualLockerOpen", f"باز کردن دستی کمد {num} ({board_ip})")
                        state.add_log(f"[مجازی] فرمان باز کردن کمد {num} ({board_ip}:{row['port']}) با تاییدیه ACK اجرا شد.")
                        return self._send_json({
                            "ok": True,
                            "wasDebounced": False,
                            "commandOutcome": "Acked",
                            "message": f"کمد {num} با تاییدیه برد (ACK) باز شد."
                        })
                    elif action == "toggle":
                        new_en = 0 if row["is_enabled"] else 1
                        new_st = ("reserved" if row["reserved_for"] else "available") if new_en else "disabled"
                        cur.execute("UPDATE lockers SET is_enabled=?, state=? WHERE number=?", (new_en, new_st, num))
                        state.conn.commit()
                        state.add_log(f"وضعیت کمد {num} تغییر کرد: {'فعال' if new_en else 'غیرفعال'}")
                        return self._send_json({"ok": True, "message": f"کمد {num} به‌روزرسانی شد."})
                    elif action == "checkin":
                        # Q11: Atomic conflict check so an already-occupied locker cannot be double-assigned
                        if row["state"] in ("occupied", "overdue"):
                            return self._send_json({
                                "ok": False,
                                "conflict": True,
                                "message": f"کمد {num} هم‌اکنون در اختیار {row['member_name']} است (جلوگیری از تداخل Q11)."
                            }, 409)
                        mname = body.get("memberName") or "عضو مهمان"
                        mid = body.get("memberId")
                        cur.execute(
                            "UPDATE lockers SET state='occupied', member_id=?, member_name=?, entered_at=?, entered_at_utc=? WHERE number=? AND state NOT IN ('occupied','overdue')",
                            (mid, mname, fmt_tehran_hm(), now_utc_iso(), num),
                        )
                        if cur.rowcount == 0:
                            return self._send_json({"ok": False, "conflict": True, "message": f"تداخل هم‌زمانی در تحویل کمد {num}."}, 409)
                        state.write_audit("Attendance", "LockerCheckIn", f"تحویل اتمیک کمد {num} به {mname}")
                        cur.execute(
                            "INSERT INTO checkins (member_id, member_name, locker_number, direction, terminal, time_label, created_utc) VALUES (?,?,?,?,?,?,?)",
                            (mid or 0, mname, num, "in", ".101", fmt_tehran_hm(), now_utc_iso()),
                        )
                        state.conn.commit()
                        state.add_log(f"ورود به کمد {num} برای {mname} ثبت شد.")
                        return self._send_json({"ok": True, "message": f"ورود در کمد {num} ثبت شد."})
                    elif action == "checkout":
                        new_st = "reserved" if row["reserved_for"] else "available"
                        cur.execute(
                            "UPDATE lockers SET state=?, member_id=NULL, member_name='', exited_at=?, exited_at_utc=? WHERE number=?",
                            (new_st, fmt_tehran_hm(), now_utc_iso(), num),
                        )
                        state.conn.commit()
                        state.add_log(f"کمد {num} آزاد شد.")
                        return self._send_json({"ok": True, "message": f"خروج کمد {num} ثبت شد."})

            if path == "/api/lockers/sync":
                state.add_log("همگام‌سازی ۶ برد مجازی کمد (۸۴ کمد) با موفقیت انجام شد.")
                return self._send_json({"ok": True, "message": "تمام ۶ برد مجازی همگام‌سازی شدند."})

            if path == "/api/lockers/long-occupied/close":
                with LOCK:
                    cur = state.conn.cursor()
                    cur.execute("UPDATE lockers SET state='available', member_id=NULL, member_name='', exited_at=?, exited_at_utc=? WHERE state='overdue'", (fmt_tehran_hm(), now_utc_iso()))
                    closed = cur.rowcount
                    state.conn.commit()
                state.add_log(f"{closed} کمد بیش‌ازحد پر به‌صورت گروهی آزاد شد.")
                return self._send_json({"ok": True, "closedCount": closed, "message": f"{closed} کمد آزاد شد."})

            # Register new member (Q10: NationalCode checksum + duplicate guard)
            if path == "/api/members":
                norm_phone = normalize_fa(str(body.get("phone") or "")).strip()
                norm_nc = normalize_fa(str(body.get("nationalCode") or "")).replace("-", "").strip()
                if norm_nc and not is_valid_iranian_national_code(norm_nc):
                    return self._send_json({"ok": False, "message": "کد ملی واردشده نامعتبر است (رقم کنترلی صحیح نیست)."}, 400)
                with LOCK:
                    cur = state.conn.cursor()
                    if norm_nc or norm_phone:
                        dup = cur.execute(
                            "SELECT member_code, full_name, debt_toman FROM members WHERE deleted_at_utc IS NULL AND ((? != '' AND national_code = ?) OR (? != '' AND phone = ?))",
                            (norm_nc, norm_nc, norm_phone, norm_phone),
                        ).fetchone()
                        if dup:
                            return self._send_json({
                                "ok": False,
                                "duplicateMemberCode": dup["member_code"],
                                "duplicateDebtToman": dup["debt_toman"],
                                "message": f"عضو با این کد ملی یا موبایل قبلاً ثبت شده است: {dup['full_name']} (کد {dup['member_code']} | بدهی: {dup['debt_toman']:,} تومان)."
                            }, 409)
                    code = str(1000 + cur.execute("SELECT COUNT(*) FROM members").fetchone()[0] + 1)
                    full_name = body.get("fullName") or "عضو جدید"
                    plan = body.get("planName") or "بدنسازی هر روز"
                    sessions = int(body.get("sessionsTotal") or (26 if "هر روز" in plan else 12))
                    paid = int(body.get("paidToman") or body.get("paidAmount") or 2500000)
                    debt = int(body.get("debtToman") or body.get("debtAmount") or 0)
                    disc = int(body.get("discountToman") or body.get("discountAmount") or 0)
                    has_ins = 1 if body.get("hasInsurance") else 0
                    cur.execute(
                        """
                        INSERT INTO members (
                            member_code, full_name, phone, national_code, gender, plan_name,
                            sessions_left, sessions_total, expiry_shamsi, status, has_insurance,
                            insurance_expiry, paid_toman, debt_toman, discount_toman, grace_days
                        ) VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,0)
                        """,
                        (
                            code, full_name, body.get("phone", ""), body.get("nationalCode", ""),
                            body.get("gender", "آقا"), plan, sessions, sessions,
                            "۱۴۰۵/۱۰/۲۹", "active", has_ins, "۱۴۰۶/۰۹/۲۹" if has_ins else "",
                            paid, debt, disc,
                        ),
                    )
                    new_id = cur.lastrowid
                    state.conn.commit()
                state.add_log(f"عضو جدید «{full_name}» (کد {code}) ثبت شد.")
                return self._send_json({"ok": True, "id": new_id, "memberCode": code, "message": "عضو جدید با موفقیت ثبت شد."})

            # Bulk member actions (grace / insurance / trash)
            if path == "/api/members/bulk":
                ids = [int(x) for x in (body.get("memberIds") or [])]
                action = body.get("action", "")
                if not ids:
                    return self._send_json({"ok": False, "message": "هیچ عضوی انتخاب نشده است."}, 400)
                with LOCK:
                    cur = state.conn.cursor()
                    placeholders = ",".join("?" for _ in ids)
                    if action == "grace":
                        days = int(body.get("days") or 1)
                        cur.execute(f"UPDATE members SET grace_days=grace_days+?, status='expiring' WHERE id IN ({placeholders})", [days, *ids])
                    elif action == "insurance":
                        cur.execute(f"UPDATE members SET has_insurance=1, insurance_expiry='۱۴۰۶/۰۹/۲۹', paid_toman=paid_toman+210000 WHERE id IN ({placeholders})", ids)
                    elif action == "trash":
                        cur.execute(f"UPDATE members SET deleted_at_utc=? WHERE id IN ({placeholders})", [now_utc_iso(), *ids])
                    else:
                        return self._send_json({"ok": False, "message": "عملیات گروهی نامعتبر"}, 400)
                    affected = cur.rowcount
                    state.conn.commit()
                state.add_log(f"عملیات گروهی ({action}) روی {affected} عضو انجام شد.")
                return self._send_json({"ok": True, "affected": affected})

            if path == "/api/members/trash/purge":
                purged = state.purge_expired_trash()
                return self._send_json({"ok": True, "purged": purged})

            # Record new tuition payment (separate modal)
            m_pay = re.match(r"^/api/members/(\d+)/payments$", path)
            if m_pay:
                mid = int(m_pay.group(1))
                amount = int(body.get("amountToman") or 0)
                method = body.get("method") or "pos"
                disc = int(body.get("discountToman") or 0)
                debt = int(body.get("debtToman") or 0)
                missed = int(body.get("missedSessions") or 0)
                note = str(body.get("note") or "")
                paid_jalali = body.get("paidJalali") or "۱۴۰۵/۰۹/۲۹"
                with LOCK:
                    cur = state.conn.cursor()
                    row = cur.execute("SELECT * FROM members WHERE id = ?", (mid,)).fetchone()
                    if not row:
                        return self._send_json({"ok": False, "message": "عضو یافت نشد"}, 404)
                    cur.execute(
                        """
                        INSERT INTO payments (member_id, paid_jalali, amount_toman, method, discount_toman, debt_toman, missed_sessions, note, created_utc)
                        VALUES (?,?,?,?,?,?,?,?,?)
                        """,
                        (mid, paid_jalali, amount, method, disc, debt, missed, note, now_utc_iso()),
                    )
                    pid = cur.lastrowid
                    cur.execute(
                        "UPDATE members SET paid_toman=paid_toman+?, discount_toman=discount_toman+?, debt_toman=?, status='active', sessions_left=sessions_total WHERE id=?",
                        (amount, disc, debt, mid),
                    )
                    state.conn.commit()
                payment = {
                    "id": pid,
                    "memberId": mid,
                    "paidJalali": paid_jalali,
                    "amountToman": amount,
                    "method": method,
                    "discountToman": disc,
                    "debtToman": debt,
                    "missedSessions": missed,
                    "note": note,
                }
                state.add_log(f"شهریه جدید ({amount:,} تومان، {method}) برای عضو #{mid} ثبت شد.")
                return self._send_json({"ok": True, "payment": payment})

            # Member actions including trash, restore, permanent-delete, link-fingerprint
            m_act = re.match(r"^/api/members/(\d+)/(renew|settle-debt|grace|insurance|reserve-locker|unreserve-locker|trash|restore|permanent-delete|link-fingerprint)$", path)
            if m_act:
                mid = int(m_act.group(1))
                act = m_act.group(2)
                with LOCK:
                    cur = state.conn.cursor()
                    row = cur.execute("SELECT * FROM members WHERE id = ?", (mid,)).fetchone()
                    if not row:
                        return self._send_json({"ok": False, "message": "عضو یافت نشد"}, 404)
                    if act == "renew":
                        # Q06: End fake payment — require explicit paidToman (never silently fabricate 2,500,000)
                        if "paidToman" not in body:
                            return self._send_json({"ok": False, "message": "ثبت مبلغ پرداختی واقعی (paidToman) هنگام تمدید الزامی است (رفع پرداخت جعلی Q06)."}, 400)
                        idem_key = str(body.get("idempotencyKey") or "").strip()
                        if idem_key:
                            if idem_key in state.seen_idempotency_keys:
                                return self._send_json({"ok": False, "duplicate": True, "message": "این تراکنش تمدید قبلاً با همین شناسه ثبت شده است (ضد دابل‌کلیک Q06)."}, 409)
                            state.seen_idempotency_keys.add(idem_key)
                        paid_now = max(0, int(body.get("paidToman", 0)))
                        pay_method = str(body.get("method") or "card_pos")
                        # Q10: Continuous renewal — preserve remaining sessions & extend from active expiry
                        prev_sessions = int(row["sessions_left"] or 0) if row["status"] == "active" else 0
                        new_sessions = int(row["sessions_total"] or 26) + max(0, prev_sessions)
                        # Q07: Only clear grace_days when real payment > 0
                        new_grace = 0 if paid_now > 0 else int(row["grace_days"] or 0)
                        cur.execute(
                            "UPDATE members SET status='active', sessions_left=?, expiry_shamsi='۱۴۰۵/۱۲/۲۹', grace_days=?, paid_toman=paid_toman+? WHERE id=?",
                            (new_sessions, new_grace, paid_now, mid),
                        )
                        state.write_audit("Subscription", "Renewed", f"تمدید {row['full_name']} با پرداختی {paid_now:,} تومان ({pay_method})", body.get("operatorName"))
                    elif act == "settle-debt":
                        idem_key = str(body.get("idempotencyKey") or "").strip()
                        if idem_key:
                            if idem_key in state.seen_idempotency_keys:
                                return self._send_json({"ok": False, "duplicate": True, "message": "این رسید تسویه قبلاً ثبت شده است (ضد دابل‌کلیک Q06)."}, 409)
                            state.seen_idempotency_keys.add(idem_key)
                        settled_amt = int(row["debt_toman"] or 0)
                        cur.execute("UPDATE members SET paid_toman=paid_toman+debt_toman, debt_toman=0 WHERE id=?", (mid,))
                        state.write_audit("Finance", "DebtSettled", f"تسویه بدهی {row['full_name']} به مبلغ {settled_amt:,} تومان", body.get("operatorName"))
                    elif act == "grace":
                        days = int(body.get("days") or 1)
                        reason = str(body.get("reason") or "").strip()
                        operator_name = str(body.get("operatorName") or "Reception").strip()
                        if days < 1 or days > 3:
                            return self._send_json({"ok": False, "message": "تعداد روزهای مهلت موقت باید بین ۱ تا ۳ روز باشد."}, 400)
                        if not reason:
                            return self._send_json({"ok": False, "message": "ثبت دلیل برای اعطای مهلت موقت الزامی است."}, 400)
                        used_grace = int(row["grace_days"] or 0)
                        if used_grace + days > 3:
                            rem = max(0, 3 - used_grace)
                            return self._send_json({"ok": False, "message": f"سقف مجاز مهلت موقت ماهانه (حداکثر ۳ روز در ماه) تکمیل شده است (باقی‌مانده: {rem} روز)."}, 400)
                        cur.execute("UPDATE members SET grace_days=grace_days+?, status='expiring' WHERE id=?", (days, mid))
                        state.add_log(f"مهلت موقت +{days} روز توسط {operator_name} برای {row['full_name']} ثبت شد | دلیل: {reason}")
                    elif act == "insurance":
                        cur.execute("UPDATE members SET has_insurance=1, insurance_expiry='۱۴۰۶/۰۹/۲۹', paid_toman=paid_toman+210000 WHERE id=?", (mid,))
                    elif act == "reserve-locker":
                        lnum = int(body.get("lockerNumber") or 0)
                        if lnum:
                            cur.execute("UPDATE members SET reserved_locker=? WHERE id=?", (lnum, mid))
                            cur.execute("UPDATE lockers SET state='reserved', reserved_for=? WHERE number=?", (row["full_name"], lnum))
                    elif act == "unreserve-locker":
                        old_l = row["reserved_locker"]
                        cur.execute("UPDATE members SET reserved_locker=NULL WHERE id=?", (mid,))
                        if old_l:
                            cur.execute("UPDATE lockers SET state='available', reserved_for='' WHERE number=?", (old_l,))
                    elif act == "trash":
                        ts = body.get("deletedAtUtc") or now_utc_iso()
                        state.push_undo({"type": "member_trash", "memberId": mid})
                        cur.execute("UPDATE members SET deleted_at_utc=? WHERE id=?", (ts, mid))
                    elif act == "restore":
                        cur.execute("UPDATE members SET deleted_at_utc=NULL WHERE id=?", (mid,))
                    elif act == "permanent-delete":
                        cur.execute("DELETE FROM members WHERE id=?", (mid,))
                    elif act == "link-fingerprint":
                        fp = str(body.get("fingerprintId") or "").strip()
                        if fp:
                            fps = json.loads(row["fingerprint_ids"] or "[]")
                            if fp not in [str(x) for x in fps]:
                                fps.append(int(fp) if fp.isdigit() else fp)
                            cur.execute("UPDATE members SET fingerprint_ids=? WHERE id=?", (json.dumps(fps), mid))
                    state.conn.commit()
                state.add_log(f"عملیات {act} برای {row['full_name']} انجام شد.")
                return self._send_json({"ok": True, "message": "عملیات با موفقیت انجام شد."})

            if path in ("/api/shift/close", "/api/shift/close-blind"):
                rep = state.get_reports("Last30Days")
                drawer = rep["shiftDrawer"]
                expected_pos = int(drawer.get("posToman", 0))
                expected_card = int(drawer.get("cardToCardToman", 0))
                expected_cash = int(drawer.get("cashToman", 0))
                expected_total = expected_pos + expected_card + expected_cash
                counted_pos = int(body.get("countedPosToman", expected_pos))
                counted_card = int(body.get("countedCardToCardToman", expected_card))
                counted_cash = int(body.get("countedCashToman", expected_cash))
                counted_total = counted_pos + counted_card + counted_cash
                variance = counted_total - expected_total
                variance_status = "matched" if variance == 0 else ("surplus" if variance > 0 else "shortage")
                closure = {
                    "id": len(state.shift_closures) + 1,
                    "closedAtTehran": fmt_tehran_hms(),
                    "operator": body.get("operatorName") or body.get("operator") or "پذیرش شیفت",
                    "note": body.get("note") or body.get("notes") or "",
                    "expectedTotalToman": expected_total,
                    "countedTotalToman": counted_total,
                    "countedPosToman": counted_pos,
                    "countedCardToCardToman": counted_card,
                    "countedCashToman": counted_cash,
                    "varianceToman": variance,
                    "varianceStatus": variance_status,
                    **drawer,
                }
                state.shift_closures.append(closure)
                state.add_log(f"صندوق شیفت کور #{closure['id']} توسط {closure['operator']} بسته شد | مغایرت: {variance:+,} تومان ({variance_status}).")
                return self._send_json({"ok": True, "closure": closure})

            if path == "/api/backups/create":
                ts = now_tehran().strftime("%Y-%m-%d_%H%M%S")
                fname = f"ClubOS_Virtual_{ts}.sqlite.bak"
                state.backup_dir.mkdir(parents=True, exist_ok=True)
                state.mirror_dir.mkdir(parents=True, exist_ok=True)
                bak_path = state.backup_dir / fname
                with LOCK:
                    dst = sqlite3.connect(str(bak_path))
                    state.conn.backup(dst)
                    dst.close()
                raw_bytes = bak_path.read_bytes()
                full_sha = hashlib.sha256(raw_bytes).hexdigest()
                sha = full_sha[:12]
                size_kb = max(1, len(raw_bytes) // 1024)
                (bak_path.with_suffix(".bak.sha256")).write_text(f"{full_sha}  {fname}\n", encoding="utf-8")
                # Q19: Encrypted off-machine mirror copy (.enc) + HMAC-SHA256
                key = hashlib.sha256(state.mcp_token.encode()).digest()
                nonce = secrets.token_bytes(16)
                stream = bytearray()
                ctr = 0
                while len(stream) < len(raw_bytes):
                    stream.extend(hashlib.sha256(key + nonce + ctr.to_bytes(4, "big")).digest())
                    ctr += 1
                cipher = bytes(a ^ b for a, b in zip(raw_bytes, stream[:len(raw_bytes)]))
                tag = hmac.new(key, b"CLUBOSENC1" + nonce + cipher, hashlib.sha256).digest()
                enc_path = state.mirror_dir / f"{fname}.enc"
                enc_path.write_bytes(b"CLUBOSENC1" + nonce + tag + cipher)
                with LOCK:
                    state.conn.execute(
                        "INSERT INTO backups (file_name, created_jalali, size_kb, sha256_short, verified) VALUES (?,?,?,?,1)",
                        (fname, f"۱۴۰۵/۰۹/۲۹ - {fmt_tehran_hm()}", size_kb, sha),
                    )
                    state.conn.commit()
                state.add_log(f"بکاپ واقعی تاییدشده ({fname} | SHA={sha}) + کپی رمزشده (.enc) ایجاد شد.")
                return self._send_json({
                    "ok": True,
                    "fileName": fname,
                    "sha256": full_sha,
                    "sha256Short": sha,
                    "sizeKb": size_kb,
                    "encryptedMirror": str(enc_path.name),
                    "message": "بکاپ واقعی با هش SHA-256 و کپی آینه‌ای رمزشده ایجاد شد."
                })

            if path == "/api/update/apply":
                return self._send_json({"ok": False, "autoApplyDisabled": True, "error": "آپدیت خودکار بی‌امضا غیرفعال است (Q03)."}, 403)

            if path == "/api/operator/select":
                op_name = str(body.get("operatorName") or "").strip()
                if not op_name:
                    return self._send_json({"ok": False, "message": "نام اپراتور الزامی است."}, 400)
                state.active_operator = op_name
                state.active_operator_role = str(body.get("role") or "reception").strip().lower()
                state.write_audit("Operator", "ShiftOperatorSelected", f"اپراتور فعال شیفت تغییر یافت به {op_name} ({state.active_operator_role})", op_name)
                return self._send_json({"ok": True, "operatorName": state.active_operator, "role": state.active_operator_role})

            if path in ("/api/settings", "/api/settings/skin"):
                if "skin" in body and body["skin"]:
                    state.settings["activeSkin"] = str(body["skin"])
                state.settings.update({k: v for k, v in body.items() if k in state.settings})
                return self._send_json({"ok": True, "settings": state.settings})

            if path == "/api/assistant/settings":
                state.assistant_settings.update(body)
                return self._send_json({"ok": True, **state.assistant_settings})

            if path == "/api/assistant/chat":
                prompt = str(body.get("message") or body.get("prompt") or "")
                boot = state.get_bootstrap()
                s = boot["summary"]
                reply = (
                    f"[دستیار مجازی ClubOS]\n"
                    f"درخواست شما: «{prompt}»\n"
                    f"وضعیت لحظه‌ای باشگاه (محیط مجازی): {s['activeMembers']} عضو فعال، "
                    f"{s['occupiedLockers']} کمد پر ({s['overdueLockers']} مورد بیش‌ازحد) و {s['todayCheckins']} تردد امروز."
                )
                return self._send_json({"ok": True, "reply": reply})

            if path == "/api/undo":
                with LOCK:
                    if not state.undo_stack:
                        return self._send_json({"ok": False, "message": "عملیاتی برای بازگشت وجود ندارد."})
                    item = state.undo_stack.pop()
                    if item["type"] == "locker":
                        p = item["prev"]
                        state.conn.execute(
                            "UPDATE lockers SET state=?, is_enabled=?, member_id=?, member_name=?, entered_at=?, exited_at=?, entered_at_utc=?, exited_at_utc=?, reserved_for=? WHERE number=?",
                            (p["state"], p["is_enabled"], p["member_id"], p["member_name"], p["entered_at"], p["exited_at"], p["entered_at_utc"], p["exited_at_utc"], p["reserved_for"], p["number"]),
                        )
                        state.conn.commit()
                    elif item["type"] == "member_trash":
                        state.conn.execute("UPDATE members SET deleted_at_utc=NULL WHERE id=?", (item["memberId"],))
                        state.conn.commit()
                return self._send_json({"ok": True, "remainingUndo": len(state.undo_stack), "message": "آخرین تغییر با موفقیت بازگردانده شد."})

            if path == "/api/live-test/connect":
                state.live_test_connected = True
                state.live_test_ip = "127.0.0.1"
                return self._send_json({"ok": True, "connected": True, "message": "اتصال به شبیه‌ساز مجازی برقرار شد (فقط Loopback)."})

            if path == "/api/live-test/disconnect":
                state.live_test_connected = False
                return self._send_json({"ok": True, "connected": False, "message": "اتصال شبیه‌ساز قطع شد."})

            if path.startswith("/api/hardware/"):
                return self._send_json({"ok": True, "virtualMode": True, "message": "فرمان سخت‌افزاری در محیط مجازی با موفقیت شبیه‌سازی شد."})

            if path == "/mcp":
                req_id = body.get("id", 1)
                method = body.get("method", "")
                params = body.get("params") or {}
                if method == "tools/list":
                    return self._send_json({
                        "jsonrpc": "2.0",
                        "id": req_id,
                        "result": {"tools": MCP_TOOL_DEFS},
                    })
                if method == "tools/call":
                    tool_name = params.get("name", "clubos_get_dashboard")
                    tool_args = params.get("arguments") or {}
                    out = state.call_mcp_tool(tool_name, tool_args)
                    return self._send_json({
                        "jsonrpc": "2.0",
                        "id": req_id,
                        "result": {"content": [{"type": "text", "text": json.dumps(out, ensure_ascii=False)}]},
                    })
                return self._send_json({
                    "jsonrpc": "2.0",
                    "id": req_id,
                    "result": {"content": [{"type": "text", "text": json.dumps(state.get_bootstrap()["summary"], ensure_ascii=False)}]},
                })

            return self._send_json({"ok": True, "virtualMode": True, "path": path})

        def _serve_static(self, url_path: str):
            # Q02: Strict path traversal & rooted-path rejection
            if ".." in url_path or ":" in url_path or "\x00" in url_path or "\\" in url_path:
                return self._send_json({"ok": False, "error": "Forbidden path."}, 403)
            rel = url_path.lstrip("/") or "index.html"
            root_resolved = web_root.resolve()
            candidate = (root_resolved / rel).resolve()
            try:
                is_inside = candidate.is_relative_to(root_resolved)
            except AttributeError:
                is_inside = str(candidate).startswith(str(root_resolved) + os.sep) or candidate == root_resolved
            if not is_inside:
                return self._send_json({"ok": False, "error": "Forbidden path traversal."}, 403)
            if not candidate.is_file():
                candidate = root_resolved / "index.html"
            if not candidate.is_file():
                return self._send_json({"ok": False, "message": f"Static file not found in {web_root}"}, 404)
            ctype, _ = mimetypes.guess_type(str(candidate))
            data = candidate.read_bytes()
            if candidate.suffix.lower() in (".html", ".htm"):
                html = data.decode("utf-8", errors="replace")
                meta = f'<meta name="clubos-session-token" content="{state.session_token}">'
                if "</head>" in html:
                    html = html.replace("</head>", f"  {meta}\n</head>", 1)
                else:
                    html = meta + html
                data = html.encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", ctype or "application/octet-stream")
            self.send_header("Content-Length", str(len(data)))
            self.send_header("X-Content-Type-Options", "nosniff")
            self.end_headers()
            self.wfile.write(data)

    return ClubOSVirtualHandler


def main():
    parser = argparse.ArgumentParser(description="ClubOS Virtual Sandbox Server v2")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=43880)
    parser.add_argument("--web-root", default=str(DEFAULT_WEB_ROOT))
    parser.add_argument("--db", default=str(DB_PATH))
    args = parser.parse_args()

    # Enforce loopback-only safety guardrail
    if args.host not in ("127.0.0.1", "localhost"):
        raise SystemExit("SAFETY BLOCK: Virtual Sandbox must bind only to 127.0.0.1 / localhost.")

    web_root = Path(args.web_root).resolve()
    state = VirtualClubState(Path(args.db))
    server = ThreadingHTTPServer((args.host, args.port), make_handler(state, web_root, args.port))
    print(f"ClubOS Virtual Sandbox v2 running at http://{args.host}:{args.port}/ (web_root={web_root})", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
