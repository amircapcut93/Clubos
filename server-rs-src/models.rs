use std::collections::HashMap;

pub fn json_escape(s: &str) -> String {
    let mut out = String::with_capacity(s.len() + 8);
    for c in s.chars() {
        match c {
            '"' => out.push_str("\\\""),
            '\\' => out.push_str("\\\\"),
            '\n' => out.push_str("\\n"),
            '\r' => out.push_str("\\r"),
            '\t' => out.push_str("\\t"),
            c if (c as u32) < 0x20 => out.push_str(&format!("\\u{:04x}", c as u32)),
            c => out.push(c),
        }
    }
    out
}

pub fn normalize_persian(s: &str) -> String {
    s.chars()
        .map(|c| match c {
            'ي' | 'ى' => 'ی',
            'ك' => 'ک',
            '۰'..='۹' => char::from_u32(('0' as u32) + (c as u32 - '۰' as u32)).unwrap_or(c),
            '٠'..='٩' => char::from_u32(('0' as u32) + (c as u32 - '٠' as u32)).unwrap_or(c),
            _ => c,
        })
        .collect::<String>()
        .to_lowercase()
}

/// Minimal flat JSON object parser (handles string, integer, bool values) for zero-dependency REST/MCP payloads.
pub fn parse_flat_json(body: &str) -> HashMap<String, String> {
    let mut map = HashMap::new();
    let trimmed = body.trim();
    if !trimmed.starts_with('{') {
        return map;
    }
    let bytes: Vec<char> = trimmed.chars().collect();
    let mut i = 1;
    let n = bytes.len();
    while i < n {
        while i < n && (bytes[i].is_whitespace() || bytes[i] == ',' || bytes[i] == '}') {
            i += 1;
        }
        if i >= n || bytes[i] != '"' {
            break;
        }
        i += 1;
        let mut key = String::new();
        while i < n && bytes[i] != '"' {
            if bytes[i] == '\\' && i + 1 < n {
                i += 1;
            }
            key.push(bytes[i]);
            i += 1;
        }
        i += 1; // skip closing quote
        while i < n && (bytes[i].is_whitespace() || bytes[i] == ':') {
            i += 1;
        }
        if i >= n {
            break;
        }
        let mut val = String::new();
        if bytes[i] == '"' {
            i += 1;
            while i < n && bytes[i] != '"' {
                if bytes[i] == '\\' && i + 1 < n {
                    i += 1;
                }
                val.push(bytes[i]);
                i += 1;
            }
            i += 1;
        } else if bytes[i] == '{' || bytes[i] == '[' {
            let open = bytes[i];
            let close = if open == '{' { '}' } else { ']' };
            let mut depth = 0;
            let mut in_str = false;
            while i < n {
                let c = bytes[i];
                if c == '"' && (i == 0 || bytes[i - 1] != '\\') {
                    in_str = !in_str;
                }
                if !in_str {
                    if c == open {
                        depth += 1;
                    } else if c == close {
                        depth -= 1;
                    }
                }
                val.push(c);
                i += 1;
                if depth == 0 {
                    break;
                }
            }
        } else {
            while i < n && bytes[i] != ',' && bytes[i] != '}' && !bytes[i].is_whitespace() {
                val.push(bytes[i]);
                i += 1;
            }
        }
        if !key.is_empty() {
            map.insert(key, val);
        }
    }
    map
}

#[derive(Clone)]
pub struct LockerTile {
    pub number: u32,
    pub board_ip: String,
    pub port: u32,
    pub state: String, // available | occupied | overdue | reserved | disabled
    pub is_enabled: bool,
    pub member_id: Option<u32>,
    pub member_name: String,
    pub reserved_for: String,
    pub entered_at: String,
    pub exited_at: String,
}

impl LockerTile {
    pub fn to_json(&self) -> String {
        format!(
            r#"{{"number":{},"boardIp":"{}","port":{},"state":"{}","isEnabled":{},"memberId":{},"memberName":"{}","reservedFor":"{}","enteredAt":"{}","exitedAt":"{}"}}"#,
            self.number,
            json_escape(&self.board_ip),
            self.port,
            json_escape(&self.state),
            self.is_enabled,
            self.member_id.map(|id| id.to_string()).unwrap_or_else(|| "null".to_string()),
            json_escape(&self.member_name),
            json_escape(&self.reserved_for),
            json_escape(&self.entered_at),
            json_escape(&self.exited_at)
        )
    }
}

#[derive(Clone)]
pub struct Member {
    pub id: u32,
    pub full_name: String,
    pub phone: String,
    pub gender: String,
    pub plan_name: String,
    pub plan_price_toman: i64,
    pub sessions_total: u32,
    pub sessions_left: u32,
    pub has_insurance: bool,
    pub insurance_expiry: String,
    pub paid_toman: i64,
    pub debt_toman: i64,
    pub discount_toman: i64,
    pub grace_days: u32,
    pub fingerprints: u32,
    pub reserved_locker: Option<u32>,
    pub status: String, // active | expiring | expired
}

impl Member {
    pub fn to_json(&self) -> String {
        format!(
            r#"{{"id":{},"fullName":"{}","phone":"{}","gender":"{}","planName":"{}","planPriceToman":{},"sessionsTotal":{},"sessionsLeft":{},"hasInsurance":{},"insuranceExpiry":"{}","paidToman":{},"debtToman":{},"discountToman":{},"graceDays":{},"fingerprints":{},"reservedLocker":{},"status":"{}"}}"#,
            self.id,
            json_escape(&self.full_name),
            json_escape(&self.phone),
            json_escape(&self.gender),
            json_escape(&self.plan_name),
            self.plan_price_toman,
            self.sessions_total,
            self.sessions_left,
            self.has_insurance,
            json_escape(&self.insurance_expiry),
            self.paid_toman,
            self.debt_toman,
            self.discount_toman,
            self.grace_days,
            self.fingerprints,
            self.reserved_locker.map(|n| n.to_string()).unwrap_or_else(|| "null".to_string()),
            json_escape(&self.status)
        )
    }
}

#[derive(Clone)]
pub struct BackupRecord {
    pub file_name: String,
    pub created_jalali: String,
    pub size_kb: u64,
    pub sha256_short: String,
    pub verified: bool,
    pub mirrored: bool,
}

impl BackupRecord {
    pub fn to_json(&self) -> String {
        format!(
            r#"{{"fileName":"{}","createdJalali":"{}","sizeKb":{},"sha256Short":"{}","verified":{},"mirrored":{}}}"#,
            json_escape(&self.file_name),
            json_escape(&self.created_jalali),
            self.size_kb,
            json_escape(&self.sha256_short),
            self.verified,
            self.mirrored
        )
    }
}

#[derive(Clone)]
pub struct UiSettings {
    pub club_name: String,
    pub subtitle: String,
    pub active_skin: String,
    pub locker_size: String,
    pub font_scale: u32,
    pub sidebar_width: u32,
    pub show_clock: bool,
    pub show_test_buttons: bool,
}

impl UiSettings {
    pub fn to_json(&self) -> String {
        format!(
            r#"{{"clubName":"{}","subtitle":"{}","activeSkin":"{}","lockerSize":"{}","fontScale":{},"sidebarWidth":{},"showClock":{},"showTestButtons":{}}}"#,
            json_escape(&self.club_name),
            json_escape(&self.subtitle),
            json_escape(&self.active_skin),
            json_escape(&self.locker_size),
            self.font_scale,
            self.sidebar_width,
            self.show_clock,
            self.show_test_buttons
        )
    }
}
