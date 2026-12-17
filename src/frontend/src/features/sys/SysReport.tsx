import { useRef, useState, type CSSProperties } from "react";
import { ErrorState, LoadingState, PageHeader } from "../../shared/components/ui";
import { sysApi, useAsync, type OnePageReport, type ReportBars, type ReportSection, type ReportTable } from "./sysApi";

/*
 * The report body uses only tables, inline styles and PNG images, so what is on screen is exactly what "Sao chép" pastes into
 * Word or Outlook (both ignore stylesheets, flex layout and SVG charts).
 */
const FONT = "Calibri, Arial, sans-serif";
const NAVY = "#1f3864";
const TONE: Record<string, string> = { blue: "#0070c0", green: "#00a651", amber: "#e6a100", red: "#e3120b", gray: "#7f7f7f" };
const SERIES = ["#1f3864", "#00a651", "#ffc000", "#0070c0", "#00b0f0"];
const FUNNEL = ["#002060", "#1f3864", "#2f5597", "#4472c4", "#5b86c9"];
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

/** Centred bars narrowing step by step: count inside the bar, conversion from the previous step on the right. */
function Funnel({ chart }: { chart: ReportBars }) {
  const max = Math.max(1, ...chart.rows.map((r) => r.values[0]!));
  return (
    <table style={table}>
      <thead><tr><th colSpan={3} style={{ ...cell, color: "#00a651", fontSize: 14, textAlign: "left" }}>{chart.title}</th></tr></thead>
      <tbody>{chart.rows.map((r, i) => {
        const width = `${Math.max(8, Math.round((r.values[0]! / max) * 100))}%`;
        const color = FUNNEL[i % FUNNEL.length]!;
        return (
          <tr key={r.label}>
            <td width="22%" style={{ ...cell, width: "22%", fontWeight: 700 }}>{r.label}</td>
            <td style={cell}>
              <table align="center" width={width} cellPadding={0} cellSpacing={0} style={{ width, margin: "0 auto", borderCollapse: "collapse" }}>
                <tbody><tr><td align="center" {...bg(color)} style={{ background: color, color: "#fff", textAlign: "center", fontSize: 14, fontWeight: 700, padding: "3px 0", fontFamily: FONT }}>{fmt(r.values[0]!)}</td></tr></tbody>
              </table>
            </td>
            <td width="18%" style={{ ...cell, width: "18%", textAlign: "center" }}>{i === 0 ? "" : `${fmt(r.values[1]!)}% bước trước`}</td>
          </tr>
        );
      })}</tbody>
    </table>
  );
}

/*
 * Round and column charts are drawn to PNG: Word and Outlook drop SVG but keep images. Without a canvas (tests) the
 * numbers are shown as a plain table, which is also the text alternative.
 */
function draw(width: number, height: number, paint: (g: CanvasRenderingContext2D) => void): string | null {
  if (typeof CanvasRenderingContext2D === "undefined") return null;
  const canvas = document.createElement("canvas");
  canvas.width = width * 2; canvas.height = height * 2;
  const g = canvas.getContext("2d");
  if (!g) return null;
  g.scale(2, 2);
  g.fillStyle = "#fff"; g.fillRect(0, 0, width, height);
  g.textBaseline = "middle";
  paint(g);
  return canvas.toDataURL("image/png");
}

const percent = (v: number, total: number) => (total ? Math.round((100 * v) / total) : 0) + "%";

function donutImage(chart: ReportBars) {
  const values = chart.rows.map((r) => r.values[0]!);
  const total = values.reduce((a, b) => a + b, 0);
  const colors = chart.rows.length === 2 ? ["#00a651", "#d9d9d9"] : STACKED;
  return draw(560, 220, (g) => {
    let from = -Math.PI / 2;
    values.forEach((v, i) => {
      const to = from + (total ? (v / total) * Math.PI * 2 : 0);
      g.beginPath(); g.arc(120, 110, 100, from, to); g.arc(120, 110, 62, to, from, true); g.closePath();
      g.fillStyle = colors[i]!; g.fill();
      from = to;
    });
    g.textAlign = "center"; g.fillStyle = colors[0]!; g.font = "bold 34px " + FONT;
    g.fillText(percent(values[0] ?? 0, total), 120, 110);
    g.textAlign = "left"; g.font = "14px " + FONT;
    chart.rows.forEach((r, i) => {
      const y = 110 - chart.rows.length * 14 + i * 28 + 14;
      g.fillStyle = colors[i]!; g.fillRect(250, y - 6, 12, 12);
      g.fillStyle = "#111"; g.fillText(`${r.label}: ${fmt(r.values[0]!)} (${percent(r.values[0]!, total)})`, 270, y);
    });
  });
}

function wrap(g: CanvasRenderingContext2D, text: string, width: number) {
  const lines: string[] = [];
  for (const word of text.split(" ")) {
    const last = lines[lines.length - 1];
    if (last !== undefined && g.measureText(last + " " + word).width <= width) lines[lines.length - 1] = last + " " + word;
    else lines.push(word);
  }
  return lines;
}

function columnImage(chart: ReportBars) {
  const stacked = chart.kind === "stacked";
  const colors = stacked ? STACKED : chart.series.length === 1 ? [TONE.green!] : SERIES;
  const max = Math.max(1, ...chart.rows.map((r) => (stacked ? r.values.reduce((a, b) => a + b, 0) : Math.max(...r.values))));
  const width = 960, top = 56, base = 300, height = 390;
  return draw(width, height, (g) => {
    g.font = "12px " + FONT;
    let x = 12;
    if (chart.series.length > 1) chart.series.forEach((s, i) => {
      g.fillStyle = colors[i]!; g.fillRect(x, 8, 10, 10);
      g.fillStyle = "#111"; g.textAlign = "left"; g.fillText(s, x + 14, 13);
      x += g.measureText(s).width + 36;
    });
    g.fillStyle = "#bfbfbf"; g.fillRect(8, base, width - 16, 1);
    const group = (width - 16) / Math.max(1, chart.rows.length);
    const bar = Math.min(56, (group * 0.8) / (stacked ? 1 : chart.series.length));
    const h = (v: number) => (v / max) * (base - top);
    g.textAlign = "center";
    chart.rows.forEach((r, i) => {
      const middle = 8 + group * i + group / 2;
      if (stacked) {
        let y = base;
        r.values.forEach((v, j) => {
          g.fillStyle = colors[j]!; g.fillRect(middle - bar / 2, y - h(v), bar, h(v));
          if (h(v) >= 14) { g.fillStyle = "#fff"; g.fillText(fmt(v), middle, y - h(v) / 2); }
          y -= h(v);
        });
        g.fillStyle = "#111"; g.font = "bold 13px " + FONT;
        g.fillText(fmt(r.values.reduce((a, b) => a + b, 0)), middle, y - 10);
        g.font = "12px " + FONT;
      } else {
        r.values.forEach((v, j) => {
          const left = middle - (bar * r.values.length) / 2 + bar * j;
          g.fillStyle = colors[j]!; g.fillRect(left, base - h(v), bar - 1, h(v));
          g.fillStyle = "#111"; g.fillText(fmt(v), left + bar / 2, base - h(v) - 8);
        });
      }
      g.fillStyle = "#333"; g.font = "10px " + FONT;
      wrap(g, r.label, group - 6).slice(0, 7).forEach((line, k) => g.fillText(line, middle, base + 12 + k * 12));
      g.font = "12px " + FONT;
    });
  });
}

function ImageChart({ chart }: { chart: ReportBars }) {
  const donut = chart.kind === "donut";
  const src = donut ? donutImage(chart) : columnImage(chart);
  return (
    <table style={table}>
      <thead><tr><th colSpan={chart.series.length + 1} style={{ ...cell, color: "#00a651", fontSize: 14, textAlign: "left" }}>{chart.title}</th></tr></thead>
      <tbody>
        {src
          ? <tr><td align="center" colSpan={chart.series.length + 1} style={{ ...cell, textAlign: "center" }}>
              <img src={src} alt={chart.title} width={donut ? 560 : 960} style={{ maxWidth: "100%", height: "auto" }} />
            </td></tr>
          : chart.rows.map((r) => <tr key={r.label}><td style={cell}>{r.label}</td>{r.values.map((v, i) => <td key={i} style={cell}>{fmt(v)}</td>)}</tr>)}
      </tbody>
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
          {s.charts.map((c) => c.kind === "funnel" ? <Funnel key={c.title} chart={c} /> : <ImageChart key={c.title} chart={c} />)}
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
