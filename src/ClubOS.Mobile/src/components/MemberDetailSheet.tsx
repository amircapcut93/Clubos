import { Calendar, CreditCard, Phone, ShieldCheck, ShieldOff, X } from 'lucide-react';
import type { MemberDetailDto } from '../api/types';
import { fa, num } from '../utils/format';

interface MemberDetailSheetProps {
  member: MemberDetailDto | null;
  loading: boolean;
  onClose: () => void;
}

export function MemberDetailSheet({ member, loading, onClose }: MemberDetailSheetProps) {
  if (!member && !loading) return null;

  return (
    <div
      className="fixed inset-0 z-50 bg-black/65 backdrop-blur-[2px] flex items-end justify-center"
      onClick={onClose}
    >
      <div
        className="sheet-up w-full max-w-lg max-h-[86vh] overflow-y-auto rounded-t-3xl bg-[var(--surface)] border-t border-[var(--line-2)] shadow-2xl p-4"
        style={{ paddingBottom: 'calc(var(--safe-bot) + 20px)' }}
        onClick={(e) => e.stopPropagation()}
      >
        <div className="w-10 h-1 rounded-full bg-[var(--line-2)] mx-auto mb-3" />

        {loading || !member ? (
          <div className="py-12 text-center text-sm text-[var(--ink-2)]">در حال بارگذاری پرونده عضو...</div>
        ) : (
          <div className="space-y-3.5">
            <div className="tac-chassis rounded-2xl p-3.5 flex items-start justify-between gap-2">
              <div className="min-w-0">
                <div className="font-extrabold text-lg text-white truncate">{member.fullName}</div>
                <div className="flex flex-wrap items-center gap-2 text-xs text-slate-300 mt-1">
                  <span className="px-2 py-0.5 rounded-md bg-white/10 num">کد {fa(member.memberCode)}</span>
                  {member.phoneNumber && (
                    <a
                      href={`tel:${member.phoneNumber}`}
                      className="inline-flex items-center gap-1 text-orange-300 ltr"
                    >
                      <Phone className="w-3.5 h-3.5" />
                      {fa(member.phoneNumber)}
                    </a>
                  )}
                  {member.reservedLockerNumber && (
                    <span className="px-2 py-0.5 rounded-md bg-blue-500/25 text-blue-200">
                      کمد VIP {fa(member.reservedLockerNumber)}
                    </span>
                  )}
                </div>
              </div>
              <button
                type="button"
                onClick={onClose}
                aria-label="بستن پرونده"
                className="w-9 h-9 rounded-xl bg-white/10 text-slate-200 flex items-center justify-center shrink-0"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            <div className="grid grid-cols-3 gap-2">
              <div className="tac-card rounded-xl p-2.5 text-center">
                <div className="text-[11px] text-[var(--ink-2)]">بدهی</div>
                <div className={`font-black text-sm mt-0.5 num ${member.totalDebtToman > 0 ? 'text-rose-500' : 'text-emerald-500'}`}>
                  {member.totalDebtToman > 0 ? `${num(member.totalDebtToman)} ت` : 'تسویه'}
                </div>
              </div>
              <div className="tac-card rounded-xl p-2.5 text-center">
                <div className="text-[11px] text-[var(--ink-2)]">بیمه ورزشی</div>
                <div className={`font-bold text-xs mt-1 inline-flex items-center gap-1 ${member.insuranceValid ? 'text-emerald-500' : 'text-amber-500'}`}>
                  {member.insuranceValid ? <ShieldCheck className="w-3.5 h-3.5" /> : <ShieldOff className="w-3.5 h-3.5" />}
                  {member.insuranceValid ? 'معتبر' : 'ندارد / منقضی'}
                </div>
              </div>
              <div className="tac-card rounded-xl p-2.5 text-center">
                <div className="text-[11px] text-[var(--ink-2)]">تخفیف کل</div>
                <div className="font-black text-sm mt-0.5 num">{num(member.totalDiscountToman)} ت</div>
              </div>
            </div>

            <div className="space-y-2">
              <h3 className="text-xs font-extrabold text-[var(--ink-2)] flex items-center gap-1.5">
                <CreditCard className="w-3.5 h-3.5 text-orange-500" />
                اشتراک‌ها ({fa(member.subscriptions.length)})
              </h3>
              {member.subscriptions.length === 0 ? (
                <div className="text-xs text-[var(--ink-2)]">اشتراکی ثبت نشده است.</div>
              ) : (
                member.subscriptions.slice(0, 4).map((s) => (
                  <div key={s.id} className="tac-card rounded-xl p-3 space-y-1">
                    <div className="flex items-center justify-between">
                      <span className="font-extrabold text-sm">{s.planTitle}</span>
                      <span className="text-[11px] font-bold px-2 py-0.5 rounded-full bg-orange-500/15 text-orange-500">
                        {fa(s.remainingSessions)} از {fa(s.totalSessions)} جلسه
                      </span>
                    </div>
                    <div className="text-[11.5px] text-[var(--ink-2)] flex items-center justify-between">
                      <span>{fa(s.startJalali)} تا {fa(s.endJalali)}</span>
                      <span className="num">پرداختی: {num(s.paidToman)} ت</span>
                    </div>
                  </div>
                ))
              )}
            </div>

            <div className="space-y-2">
              <h3 className="text-xs font-extrabold text-[var(--ink-2)] flex items-center gap-1.5">
                <Calendar className="w-3.5 h-3.5 text-orange-500" />
                ترددهای اخیر
              </h3>
              {member.recentAttendances.length === 0 ? (
                <div className="text-xs text-[var(--ink-2)]">ترددی ثبت نشده است.</div>
              ) : (
                <div className="space-y-1.5">
                  {member.recentAttendances.slice(0, 6).map((a, idx) => (
                    <div
                      key={idx}
                      className="tac-card rounded-xl px-3 py-2 flex items-center justify-between text-xs"
                    >
                      <div>
                        <div className="font-bold num">{fa(a.enteredTehran)}</div>
                        {a.isBlocked && (
                          <div className="text-rose-500 text-[11px]">{a.blockReason || 'ورود مسدود'}</div>
                        )}
                      </div>
                      <div className="text-left">
                        {a.lockerNumber ? (
                          <span className="px-2 py-0.5 rounded-md bg-orange-500/15 text-orange-500 font-bold">
                            کمد {fa(a.lockerNumber)}
                          </span>
                        ) : (
                          <span className="text-[var(--ink-3)]">—</span>
                        )}
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>
        )}
      </div>
    </div>
  );
}
