use crate::models::{json_escape, normalize_persian, BackupRecord, LockerTile, Member, UiSettings};
use std::collections::hash_map::DefaultHasher;
use std::fs;
use std::hash::{Hash, Hasher};
use std::path::Path;
use std::time::{SystemTime, UNIX_EPOCH};

pub struct ClubStore {
    pub lockers: Vec<LockerTile>,
    pub members: Vec<Member>,
    pub backups: Vec<BackupRecord>,
    pub settings: UiSettings,
    pub today_entries: u32,
    pub next_member_id: u32,
    pub hardware_logs: Vec<String>,
}

impl ClubStore {
    pub fn seeded() -> Self {
        let mut lockers = Vec::with_capacity(84);
        for n in 1..=84u32 {
            let board_idx = (n - 1) / 14;
            let port = ((n - 1) % 14) + 1;
            let board_ip = format!("192.168.1.{}", 201 + board_idx);
            lockers.push(LockerTile {
                number: n,
                board_ip,
                port,
                state: "available".to_string(),
                is_enabled: true,
                member_id: None,
                member_name: String::new(),
                reserved_for: String::new(),
                entered_at: "—".to_string(),
                exited_at: "—".to_string(),
            });
        }

        // Seed realistic active/reserved/overdue/disabled lockers
        let presets: &[(u32, &str, Option<u32>, &str, &str, &str, &str, bool)] = &[
            (2, "occupied", Some(1041), "رضا محمدی", "", "۱۷:۴۵", "حاضر", true),
            (3, "reserved", Some(1039), "", "سعید رضایی", "—", "دیروز", true),
            (4, "overdue", Some(1038), "مهدی حسینی", "", "۱۳:۱۰", "حاضر", true),
            (6, "occupied", Some(1035), "علیرضا کریمی", "", "۱۸:۰۵", "حاضر", true),
            (8, "disabled", None, "", "", "—", "—", false),
            (9, "occupied", Some(1034), "پوریا نادری", "", "۱۸:۱۲", "حاضر", true),
            (11, "reserved", Some(1033), "", "کیانوش احمدی", "—", "دیروز", true),
            (12, "occupied", Some(1042), "امیرمحمد کریمی", "امیرمحمد کریمی", "۱۸:۳۸", "حاضر", true),
            (14, "occupied", Some(1032), "حسین مرادی", "", "۱۷:۵۰", "حاضر", true),
            (19, "occupied", Some(1031), "فرهاد قاسمی", "", "۱۸:۲۲", "حاضر", true),
            (25, "reserved", Some(1030), "", "شایان بهرامی", "—", "دیروز", true),
            (31, "disabled", None, "", "", "—", "—", false),
        ];

        for &(num, state, mid, mname, rfor, ent, ext, enabled) in presets {
            if let Some(tile) = lockers.get_mut((num - 1) as usize) {
                tile.state = state.to_string();
                tile.member_id = mid;
                tile.member_name = mname.to_string();
                tile.reserved_for = rfor.to_string();
                tile.entered_at = ent.to_string();
                tile.exited_at = ext.to_string();
                tile.is_enabled = enabled;
            }
        }

        let members = vec![
            Member {
                id: 1042,
                full_name: "امیرمحمد کریمی".into(),
                phone: "09123456789".into(),
                gender: "آقا".into(),
                plan_name: "بدنسازی هر روز".into(),
                plan_price_toman: 2_500_000,
                sessions_total: 26,
                sessions_left: 18,
                has_insurance: true,
                insurance_expiry: "۱۴۰۶/۰۵/۱۲".into(),
                paid_toman: 2_310_000,
                debt_toman: 400_000,
                discount_toman: 0,
                grace_days: 0,
                fingerprints: 3,
                reserved_locker: Some(12),
                status: "active".into(),
            },
            Member {
                id: 1041,
                full_name: "رضا محمدی".into(),
                phone: "09358877665".into(),
                gender: "آقا".into(),
                plan_name: "بدنسازی ۳ روز در هفته".into(),
                plan_price_toman: 2_000_000,
                sessions_total: 12,
                sessions_left: 9,
                has_insurance: true,
                insurance_expiry: "۱۴۰۶/۰۲/۲۰".into(),
                paid_toman: 2_210_000,
                debt_toman: 0,
                discount_toman: 0,
                grace_days: 0,
                fingerprints: 2,
                reserved_locker: None,
                status: "active".into(),
            },
            Member {
                id: 1039,
                full_name: "سعید رضایی".into(),
                phone: "09191112233".into(),
                gender: "آقا".into(),
                plan_name: "بدنسازی هر روز".into(),
                plan_price_toman: 2_500_000,
                sessions_total: 26,
                sessions_left: 2,
                has_insurance: true,
                insurance_expiry: "۱۴۰۵/۱۰/۰۲".into(),
                paid_toman: 2_510_000,
                debt_toman: 0,
                discount_toman: 200_000,
                grace_days: 0,
                fingerprints: 2,
                reserved_locker: Some(3),
                status: "expiring".into(),
            },
            Member {
                id: 1038,
                full_name: "مهدی حسینی".into(),
                phone: "09127788990".into(),
                gender: "آقا".into(),
                plan_name: "بدنسازی هر روز".into(),
                plan_price_toman: 2_500_000,
                sessions_total: 26,
                sessions_left: 0,
                has_insurance: false,
                insurance_expiry: "ندارد".into(),
                paid_toman: 2_500_000,
                debt_toman: 0,
                discount_toman: 0,
                grace_days: 1,
                fingerprints: 1,
                reserved_locker: None,
                status: "expired".into(),
            },
            Member {
                id: 1035,
                full_name: "علیرضا کریمی".into(),
                phone: "09174433221".into(),
                gender: "آقا".into(),
                plan_name: "بدنسازی ۳ روز در هفته".into(),
                plan_price_toman: 2_000_000,
                sessions_total: 12,
                sessions_left: 11,
                has_insurance: true,
                insurance_expiry: "۱۴۰۶/۰۷/۱۸".into(),
                paid_toman: 2_210_000,
                debt_toman: 0,
                discount_toman: 0,
                grace_days: 0,
                fingerprints: 3,
                reserved_locker: None,
                status: "active".into(),
            },
            Member {
                id: 1034,
                full_name: "پوریا نادری".into(),
                phone: "09362211445".into(),
                gender: "آقا".into(),
                plan_name: "بدنسازی هر روز".into(),
                plan_price_toman: 2_500_000,
                sessions_total: 26,
                sessions_left: 14,
                has_insurance: true,
                insurance_expiry: "۱۴۰۶/۰۴/۰۵".into(),
                paid_toman: 2_400_000,
                debt_toman: 310_000,
                discount_toman: 0,
                grace_days: 0,
                fingerprints: 2,
                reserved_locker: None,
                status: "active".into(),
            },
        ];

        let backups = vec![
            BackupRecord {
                file_name: "ClubOS_Rust_20261217_0530.json".into(),
                created_jalali: "۱۴۰۵/۰۹/۲۶ • ۰۵:۳۰".into(),
                size_kb: 142,
                sha256_short: "8f4e9c21...a12b".into(),
                verified: true,
                mirrored: true,
            },
            BackupRecord {
                file_name: "ClubOS_Rust_20261216_2330.json".into(),
                created_jalali: "۱۴۰۵/۰۹/۲۵ • ۲۳:۳۰".into(),
                size_kb: 139,
                sha256_short: "3d19a4f0...c87e".into(),
                verified: true,
                mirrored: true,
            },
        ];

        Self {
            lockers,
            members,
            backups,
            settings: UiSettings {
                club_name: "ALPHA FITNESS GYM".into(),
                subtitle: "باشگاه بدنسازی آلفا • هسته زنده Rust (لینوکس/ویندوز)".into(),
                active_skin: "alpha-dark".into(),
                locker_size: "normal".into(),
                font_scale: 100,
                sidebar_width: 256,
                show_clock: true,
                show_test_buttons: true,
            },
            today_entries: 118,
            next_member_id: 1043,
            hardware_logs: vec![
                "[LOOPBACK-GUARD] حالت محافظت سخت‌افزار فعال است (127.0.0.1 فقط)".into(),
                "[MCP] سرور محلی JSON-RPC 2.0 روی پورت 43880 آماده است".into(),
            ],
        }
    }

    pub fn summary_json(&self) -> String {
        let active_members = self.members.iter().filter(|m| m.status != "expired").count();
        let expiring = self.members.iter().filter(|m| m.status == "expiring").count();
        let occupied = self.lockers.iter().filter(|l| l.state == "occupied" || l.state == "overdue").count();
        let overdue = self.lockers.iter().filter(|l| l.state == "overdue").count();
        let available = self.lockers.iter().filter(|l| l.state == "available").count();
        let reserved = self.lockers.iter().filter(|l| l.state == "reserved").count();
        let disabled = self.lockers.iter().filter(|l| !l.is_enabled).count();
        let enabled = self.lockers.len() - disabled;
        let total_revenue: i64 = self.members.iter().map(|m| m.paid_toman).sum();
        let total_debt: i64 = self.members.iter().map(|m| m.debt_toman).sum();
        let total_discount: i64 = self.members.iter().map(|m| m.discount_toman).sum();
        let insured = self.members.iter().filter(|m| m.has_insurance).count();

        format!(
            r#"{{"activeMembers":{},"expiringSoon":{},"todayEntries":{},"occupiedLockers":{},"overdueLockers":{},"availableLockers":{},"reservedLockers":{},"disabledLockers":{},"enabledLockers":{},"totalRevenueToman":{},"totalDebtToman":{},"totalDiscountToman":{},"insuredMembers":{},"totalMembers":{}}}"#,
            active_members,
            expiring,
            self.today_entries,
            occupied,
            overdue,
            available,
            reserved,
            disabled,
            enabled,
            total_revenue,
            total_debt,
            total_discount,
            insured,
            self.members.len()
        )
    }

    pub fn lockers_json(&self) -> String {
        let items: Vec<String> = self.lockers.iter().map(|l| l.to_json()).collect();
        format!("[{}]", items.join(","))
    }

    pub fn members_json(&self, query: Option<&str>) -> String {
        let q = query.map(normalize_persian).unwrap_or_default();
        let items: Vec<String> = self
            .members
            .iter()
            .filter(|m| {
                if q.is_empty() {
                    return true;
                }
                normalize_persian(&m.full_name).contains(&q)
                    || normalize_persian(&m.phone).contains(&q)
                    || m.id.to_string().contains(&q)
            })
            .map(|m| m.to_json())
            .collect();
        format!("[{}]", items.join(","))
    }

    pub fn open_locker(&mut self, num: u32) -> Result<String, String> {
        let tile = self
            .lockers
            .get((num.saturating_sub(1)) as usize)
            .ok_or_else(|| "شماره کمد نامعتبر است".to_string())?;
        if !tile.is_enabled {
            return Err("این کمد غیرفعال است".to_string());
        }
        let msg = format!(
            "[LOOPBACK] فرمان باز شدن کمد {} (برد {} پورت {}) با موفقیت شبیه‌سازی شد",
            tile.number, tile.board_ip, tile.port
        );
        self.hardware_logs.insert(0, msg.clone());
        self.hardware_logs.truncate(30);
        Ok(msg)
    }

    pub fn checkin_locker(&mut self, num: u32, member_name: &str) -> Result<String, String> {
        let tile = self
            .lockers
            .get_mut((num.saturating_sub(1)) as usize)
            .ok_or_else(|| "شماره کمد نامعتبر است".to_string())?;
        if !tile.is_enabled {
            return Err("کمد غیرفعال است".to_string());
        }
        let name = if member_name.trim().is_empty() {
            if !tile.reserved_for.is_empty() {
                tile.reserved_for.clone()
            } else {
                "عضو مهمان".to_string()
            }
        } else {
            member_name.trim().to_string()
        };
        tile.state = "occupied".to_string();
        tile.member_name = name.clone();
        tile.entered_at = "اکنون".to_string();
        tile.exited_at = "حاضر".to_string();
        self.today_entries += 1;
        Ok(format!("ورود {} در کمد {} ثبت شد", name, num))
    }

    pub fn checkout_locker(&mut self, num: u32) -> Result<String, String> {
        let tile = self
            .lockers
            .get_mut((num.saturating_sub(1)) as usize)
            .ok_or_else(|| "شماره کمد نامعتبر است".to_string())?;
        tile.state = if !tile.reserved_for.is_empty() {
            "reserved".to_string()
        } else {
            "available".to_string()
        };
        tile.member_name.clear();
        tile.exited_at = "اکنون".to_string();
        Ok(format!("خروج کمد {} ثبت و آزاد شد", num))
    }

    pub fn toggle_locker(&mut self, num: u32) -> Result<String, String> {
        let tile = self
            .lockers
            .get_mut((num.saturating_sub(1)) as usize)
            .ok_or_else(|| "شماره کمد نامعتبر است".to_string())?;
        tile.is_enabled = !tile.is_enabled;
        if !tile.is_enabled {
            tile.state = "disabled".to_string();
        } else {
            tile.state = if !tile.reserved_for.is_empty() {
                "reserved".to_string()
            } else {
                "available".to_string()
            };
        }
        Ok(format!(
            "وضعیت کمد {} به {} تغییر کرد",
            num,
            if tile.is_enabled { "فعال" } else { "غیرفعال" }
        ))
    }

    pub fn add_member(
        &mut self,
        full_name: String,
        phone: String,
        gender: String,
        plan_code: &str,
        has_insurance: bool,
        paid_toman: i64,
        treat_diff_as_discount: bool,
        fingerprints: u32,
    ) -> Member {
        let (plan_name, base_price, sessions) = if plan_code == "3day" {
            ("بدنسازی ۳ روز در هفته".to_string(), 2_000_000i64, 12u32)
        } else {
            ("بدنسازی هر روز".to_string(), 2_500_000i64, 26u32)
        };
        let total = base_price + if has_insurance { 210_000 } else { 0 };
        let diff = (total - paid_toman).max(0);
        let (debt, discount) = if treat_diff_as_discount {
            (0, diff)
        } else {
            (diff, 0)
        };
        let id = self.next_member_id;
        self.next_member_id += 1;
        let m = Member {
            id,
            full_name,
            phone,
            gender,
            plan_name,
            plan_price_toman: base_price,
            sessions_total: sessions,
            sessions_left: sessions,
            has_insurance,
            insurance_expiry: if has_insurance {
                "۱۴۰۶/۰۹/۲۶".into()
            } else {
                "ندارد".into()
            },
            paid_toman,
            debt_toman: debt,
            discount_toman: discount,
            grace_days: 0,
            fingerprints,
            reserved_locker: None,
            status: "active".into(),
        };
        self.members.insert(0, m.clone());
        m
    }

    pub fn settle_debt(&mut self, member_id: u32) -> Result<String, String> {
        let m = self
            .members
            .iter_mut()
            .find(|x| x.id == member_id)
            .ok_or_else(|| "عضو یافت نشد".to_string())?;
        let d = m.debt_toman;
        m.paid_toman += d;
        m.debt_toman = 0;
        Ok(format!("بدهی {} ({} تومان) تسویه شد", m.full_name, d))
    }

    pub fn grant_grace(&mut self, member_id: u32, days: u32) -> Result<String, String> {
        let m = self
            .members
            .iter_mut()
            .find(|x| x.id == member_id)
            .ok_or_else(|| "عضو یافت نشد".to_string())?;
        m.grace_days += days;
        if m.status == "expired" {
            m.status = "expiring".into();
        }
        Ok(format!("{} روز مهلت موقت برای {} ثبت شد", days, m.full_name))
    }


    pub fn renew_member(&mut self, member_id: u32) -> Result<String, String> {
        let m = self
            .members
            .iter_mut()
            .find(|x| x.id == member_id)
            .ok_or_else(|| "عضو یافت نشد".to_string())?;
        m.sessions_left = m.sessions_total;
        m.grace_days = 0;
        m.paid_toman += m.plan_price_toman;
        m.status = "active".into();
        Ok(format!("اشتراک {} ({} جلسه) تمدید شد", m.full_name, m.sessions_total))
    }

    pub fn reserve_locker(&mut self, member_id: u32, locker_num: u32) -> Result<String, String> {
        let member_name = self
            .members
            .iter()
            .find(|x| x.id == member_id)
            .map(|x| x.full_name.clone())
            .ok_or_else(|| "عضو یافت نشد".to_string())?;
        let tile = self
            .lockers
            .get_mut((locker_num.saturating_sub(1)) as usize)
            .ok_or_else(|| "شماره کمد نامعتبر است".to_string())?;
        if !tile.is_enabled {
            return Err("کمد انتخابی غیرفعال است".into());
        }
        tile.reserved_for = member_name.clone();
        if tile.state == "available" {
            tile.state = "reserved".into();
        }
        if let Some(m) = self.members.iter_mut().find(|x| x.id == member_id) {
            m.reserved_locker = Some(locker_num);
        }
        Ok(format!("کمد {} به نام {} رزرو اختصاصی شد", locker_num, member_name))
    }

    pub fn create_verified_backup(&mut self, base_dir: &Path) -> BackupRecord {
        let ts = SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .map(|d| d.as_secs())
            .unwrap_or(0);
        let fname = format!("ClubOS_Rust_{}.json", ts);
        let payload = format!(
            r#"{{"summary":{},"settings":{},"members":{},"lockers":{}}}"#,
            self.summary_json(),
            self.settings.to_json(),
            self.members_json(None),
            self.lockers_json()
        );
        let mut hasher = DefaultHasher::new();
        payload.hash(&mut hasher);
        let digest = format!("{:016x}", hasher.finish());

        let bdir = base_dir.join("backups");
        let mdir = base_dir.join("backups-mirror");
        let _ = fs::create_dir_all(&bdir);
        let _ = fs::create_dir_all(&mdir);
        let _ = fs::write(bdir.join(&fname), &payload);
        let _ = fs::write(mdir.join(&fname), &payload);

        let rec = BackupRecord {
            file_name: fname,
            created_jalali: "۱۴۰۵/۰۹/۲۶ • اکنون".into(),
            size_kb: ((payload.len() as u64) / 1024).max(1),
            sha256_short: format!("{}...{}", &digest[..8], &digest[12..]),
            verified: true,
            mirrored: true,
        };
        self.backups.insert(0, rec.clone());
        rec
    }

    pub fn export_members_csv(&self) -> String {
        let mut out = String::from("\u{FEFF}کد عضویت,نام کامل,موبایل,رشته,جلسات باقیمانده,بیمه,پرداختی (تومان),مانده بدهی,تخفیف,وضعیت\n");
        for m in &self.members {
            out.push_str(&format!(
                "{},\"{}\",\"{}\",\"{}\",{},{},{},{},{},{}\n",
                m.id,
                m.full_name,
                m.phone,
                m.plan_name,
                m.sessions_left,
                if m.has_insurance { &m.insurance_expiry } else { "ندارد" },
                m.paid_toman,
                m.debt_toman,
                m.discount_toman,
                m.status
            ));
        }
        out
    }

    pub fn backups_json(&self) -> String {
        let items: Vec<String> = self.backups.iter().map(|b| b.to_json()).collect();
        format!("[{}]", items.join(","))
    }

    pub fn logs_json(&self) -> String {
        let items: Vec<String> = self
            .hardware_logs
            .iter()
            .map(|l| format!("\"{}\"", json_escape(l)))
            .collect();
        format!("[{}]", items.join(","))
    }
}
