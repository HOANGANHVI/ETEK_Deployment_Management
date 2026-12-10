// Date helpers. Dates are plain "YYYY-MM-DD" strings interpreted in Asia/Ho_Chi_Minh.
export const TZ = "Asia/Ho_Chi_Minh";

export function todayVN(now: Date = new Date()): string {
  return new Intl.DateTimeFormat("en-CA", { timeZone: TZ, year: "numeric", month: "2-digit", day: "2-digit" }).format(now);
}
const utc = (s: string) => Date.UTC(+s.slice(0, 4), +s.slice(5, 7) - 1, +s.slice(8, 10));
export const addDays = (s: string, n: number) => new Date(utc(s) + n * 86400000).toISOString().slice(0, 10);
/** a - b in days */
export const diffDays = (a: string, b: string) => Math.round((utc(a) - utc(b)) / 86400000);
export const isWorkday = (s: string) => { const d = new Date(utc(s)).getUTCDay(); return d !== 0 && d !== 6; };
export function eachDay(from: string, to: string): string[] {
  const out: string[] = [];
  for (let d = from; d <= to; d = addDays(d, 1)) out.push(d);
  return out;
}
export const workdaysIn = (from: string, to: string) => eachDay(from, to).filter(isWorkday);
export const fmtDate = (s?: string) => (s ? `${s.slice(8, 10)}/${s.slice(5, 7)}/${s.slice(0, 4)}` : "—");
export const fmtShort = (s: string) => `${s.slice(8, 10)}/${s.slice(5, 7)}`;
export function fmtDateTime(iso: string): string {
  return new Intl.DateTimeFormat("vi-VN", { timeZone: TZ, dateStyle: "short", timeStyle: "short" }).format(new Date(iso));
}
export const monthStart = (s: string) => `${s.slice(0, 7)}-01`;
export function monthEnd(s: string) {
  const y = +s.slice(0, 4), m = +s.slice(5, 7);
  return new Date(Date.UTC(y, m, 0)).toISOString().slice(0, 10);
}
export function prevMonthStart(s: string) {
  const y = +s.slice(0, 4), m = +s.slice(5, 7);
  return new Date(Date.UTC(y, m - 2, 1)).toISOString().slice(0, 10);
}
export function quarterStart(s: string) {
  const y = +s.slice(0, 4), m = +s.slice(5, 7);
  return `${y}-${String(Math.floor((m - 1) / 3) * 3 + 1).padStart(2, "0")}-01`;
}
export function quarterEnd(s: string) {
  const qs = quarterStart(s);
  return monthEnd(`${qs.slice(0, 4)}-${String(+qs.slice(5, 7) + 2).padStart(2, "0")}-01`);
}
export const weekStart = (s: string) => { const d = new Date(utc(s)).getUTCDay(); return addDays(s, -((d + 6) % 7)); };
