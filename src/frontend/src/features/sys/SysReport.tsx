import { Fragment, useRef, useState, type CSSProperties } from "react";
import { ErrorState, LoadingState, PageHeader } from "../../shared/components/ui";
import { sysApi, useAsync, type OnePageReport, type ReportBars, type ReportSection, type ReportTable } from "./sysApi";

/*
 * The report body uses only tables and inline styles, so what is on screen is exactly what "Sao chép" pastes into
 * Word or Outlook (both ignore stylesheets, flex layout and SVG charts).
 */
const FONT = "Calibri, Arial, sans-serif";
const NAVY = "#1f3864";
const TONE: Record<string, string> = { blue: "#0070c0", green: "#00a651", amber: "#e6a100", red: "#e3120b", gray: "#7f7f7f" };
const SERIES = ["#1f3864", "#00a651", "#ffc000", "#e3120b"];
const STACKED = ["#00a651", "#ffc000", "#e3120b", "#a6a6a6"];
const cell: CSSProperties = { border: "1px solid #8ea9c1", padding: "4px 8px", fontSize: 12, fontFamily: FONT, verticalAlign: "top" };
const table: CSSProperties = { borderCollapse: "collapse", width: "100%", marginBottom: 14, fontFamily: FONT };
// Outlook reads the old bgcolor attribute more reliably than CSS; React types do not list it.
const bg = (color: string | undefined) => ({ bgcolor: color }) as object;

function Kpis({ section }: { section: ReportSection }) {
  const rows = [];
  for (let i = 0; i < section.kpis.length; i += 5) rows.push(section.kpis.slice(i, i + 5));
  return (
    <table cellPadding={0} cellSpacing={6} style={{ width: "100%", borderCollapse: "separate", borderSpacing: 6, marginBottom: 8, tableLayout: "fixed" }}>
      <tbody>{rows.map((r, i) => (
        <tr key={i}>{r.map((k) => (
          <td key={k.label} {...bg(TONE[k.tone])} style={{ background: TONE[k.tone], color: "#fff", textAlign: "center", padding: "8px 6px", borderRadius: 8, fontFamily: FONT }}>
            <div style={{ fontSize: 12, color: "#fff" }}>{k.label}</div>
            <div style={{ fontSize: k.value.length > 12 ? 17 : 26, fontWeight: 700, color: "#fff" }}>{k.value}</div>
          </td>
        ))}{Array.from({ length: 5 - r.length }, (_, j) => <td key={"x" + j} />)}</tr>
      ))}</tbody>
    </table>
  );
}

const fmt = (v: number) => v.toLocaleString("vi-VN");

/** Horizontal bars made of coloured cells. Several series are stacked when `stacked`, otherwise one line each. */
function Bars({ chart }: { chart: ReportBars }) {
  const stacked = chart.series.includes("Trễ");
  const colors = stacked ? STACKED : SERIES;
  const max = Math.max(1, ...chart.rows.map((r) => (stacked ? r.values.reduce((a, b) => a + b, 0) : Math.max(...r.values))));
  const bar = (parts: { v: number; color: string }[]) => (
    <table cellPadding={0} cellSpacing={0} style={{ width: "100%", borderCollapse: "collapse" }}>
      <tbody><tr>
        {parts.filter((p) => p.v > 0).map((p, i) => (
          <td key={i} width={`${(p.v / max) * 88}%`} {...bg(p.color)} style={{ width: `${(p.v / max) * 88}%`, background: p.color, height: 14, fontSize: 9, lineHeight: "14px" }}>&nbsp;</td>
        ))}
        <td style={{ fontSize: 11, paddingLeft: 6, whiteSpace: "nowrap", fontFamily: FONT }}>{stacked ? fmt(parts.reduce((a, p) => a + p.v, 0)) : fmt(parts[0]!.v)}</td>
      </tr></tbody>
    </table>
  );
  return (
    <table style={table}>
      <thead>
        <tr><th colSpan={2} style={{ ...cell, color: "#00a651", fontSize: 14, textAlign: "left" }}>{chart.title}</th></tr>
        {chart.series.length > 1 && <tr><td colSpan={2} style={cell}>{chart.series.map((s, i) => (
          <span key={s} style={{ marginRight: 14 }}><span style={{ color: colors[i] }}>■</span> {s}</span>
        ))}</td></tr>}
      </thead>
      <tbody>{chart.rows.map((r) => (
        <tr key={r.label}>
          <td width="34%" style={{ ...cell, width: "34%" }}>{r.label}{stacked && <div style={{ color: "#595959", fontSize: 11 }}>{chart.series.map((s, i) => `${s}: ${r.values[i]}`).join(" · ")}</div>}</td>
          <td style={cell}>{stacked
            ? bar(r.values.map((v, i) => ({ v, color: colors[i]! })))
            : r.values.map((v, i) => <Fragment key={i}>{bar([{ v, color: colors[i]! }])}</Fragment>)}</td>
        </tr>
      ))}</tbody>
    </table>
  );
}

function Table({ t }: { t: ReportTable }) {
  return (
    <table style={table}>
      <thead>
        <tr><th colSpan={t.columns.length} {...bg("#00b0f0")} style={{ ...cell, background: "#00b0f0", textAlign: "center" }}>{t.title}</th></tr>
        <tr>{t.columns.map((c) => <th key={c} {...bg("#fce4d6")} style={{ ...cell, background: "#fce4d6" }}>{c}</th>)}</tr>
      </thead>
      <tbody>
        {t.rows.length === 0 && <tr><td colSpan={t.columns.length} style={{ ...cell, textAlign: "center" }}>Không có</td></tr>}
        {t.rows.map((r, i) => <tr key={i}>{r.map((v, j) => <td key={j} style={cell}>{v}</td>)}</tr>)}
      </tbody>
    </table>
  );
}

export function ReportBody({ report }: { report: OnePageReport }) {
  return (
    <div style={{ fontFamily: FONT, color: "#111", background: "#fff" }}>
      <div style={{ fontSize: 22, fontWeight: 700, color: NAVY }}>{report.title}</div>
      <div style={{ fontSize: 13, marginBottom: 10 }}><b>Tuần: {report.week}</b> &nbsp;·&nbsp; Ngày: {report.today}</div>
      {report.sections.map((s) => (
        <div key={s.title}>
          <div style={{ fontSize: 17, fontWeight: 700, color: NAVY, borderBottom: "2px solid #00b0f0", margin: "14px 0 6px" }}>{s.title}</div>
          <Kpis section={s} />
          {s.charts.map((c) => <Bars key={c.title} chart={c} />)}
          {s.tables.map((t) => <Table key={t.title} t={t} />)}
        </div>
      ))}
    </div>
  );
}

/** Rich copy (HTML + plain text). The async clipboard needs https/localhost, so selection copy is the fallback. */
async function copyNode(node: HTMLElement): Promise<void> {
  if (navigator.clipboard && typeof ClipboardItem !== "undefined") {
    await navigator.clipboard.write([new ClipboardItem({
      "text/html": new Blob([node.innerHTML], { type: "text/html" }),
      "text/plain": new Blob([node.innerText ?? node.textContent ?? ""], { type: "text/plain" }),
    })]);
    return;
  }
  const range = document.createRange();
  range.selectNodeContents(node);
  const sel = window.getSelection()!;
  sel.removeAllRanges(); sel.addRange(range);
  const ok = document.execCommand("copy");
  sel.removeAllRanges();
  if (!ok) throw new Error("copy");
}

export function SysReportPage() {
  const [year, setYear] = useState<number | undefined>(undefined);
  const [receive, setReceive] = useState<string[] | undefined>(undefined);
  const [copied, setCopied] = useState<string | null>(null);
  const body = useRef<HTMLDivElement>(null);
  const res = useAsync(() => sysApi.onePage(year, receive), [year, receive?.join()]);
  const r = res.data && Array.isArray(res.data.sections) ? res.data : null;

  const copy = async () => {
    try { await copyNode(body.current!); setCopied("Đã sao chép. Dán vào Word hoặc Outlook."); }
    catch { setCopied("Trình duyệt không cho sao chép."); }
  };
  const toggle = (id: string) => {
    const now = r!.departments.filter((d) => d.selected).map((d) => d.id);
    const next = now.includes(id) ? now.filter((x) => x !== id) : [...now, id];
    if (next.length) setReceive(next);
  };

  return (
    <>
      <PageHeader title="Báo cáo One Page" actions={r && <>
        <label className="muted">Năm <select value={r.year} onChange={(e) => { setYear(Number(e.target.value)); setReceive(undefined); }} aria-label="Năm">
          {[0, 1, 2].map((i) => Number(r.today.slice(-4)) - i).map((y) => <option key={y} value={y}>{y}</option>)}
        </select></label>
        <button className="btn primary" onClick={() => void copy()}>Sao chép toàn bộ</button>
        <a className="btn" href={sysApi.onePageExcelUrl(year, receive)} download>Tải Excel</a>
      </>} />
      {copied && <p role="status" className="account-ok">{copied}</p>}
      {res.loading ? <LoadingState label="Đang lập báo cáo…" /> : res.error || !r ? <ErrorState message={res.error?.message ?? "Phản hồi báo cáo không đúng định dạng."} onRetry={res.reload} /> : (
        <>
          <details className="report-units">
            <summary>Phòng tiếp nhận được tính cho YCKH ({r.departments.filter((d) => d.selected).length}/{r.departments.length})</summary>
            {r.departments.map((d) => (
              <label key={d.id}><input type="checkbox" checked={d.selected} onChange={() => toggle(d.id)} /> {d.name} ({d.requirements})</label>
            ))}
          </details>
          <div className="report-sheet"><div ref={body}><ReportBody report={r} /></div></div>
        </>
      )}
    </>
  );
}
