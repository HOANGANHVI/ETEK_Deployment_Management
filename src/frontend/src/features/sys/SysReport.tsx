import { useRef, useState, type CSSProperties, type ReactNode } from "react";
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
/** Same colours as the SYS dashboard funnel: grey, light blues, blues, then amber (negotiation) and green (signed). */
const STEP_COLORS = ["#a6a9ad", "#c9ddf5", "#a9c8ef", "#5b9bd5", "#2e75d6", "#1f5fbf", "#f0a30a", "#2f9e44"];
const FIRST_CLOSING_STEP = 5;   // steps 5-7 close the deal
const STEP_DARK_TEXT = new Set([1, 2]);   // the two lightest bars need dark text
const STACKED = ["#00a651", "#ffc000", "#e3120b", "#a6a6a6"];
const cell: CSSProperties = { border: "1px solid #8ea9c1", padding: "4px 8px", fontSize: 12, fontFamily: FONT, verticalAlign: "top" };
// Outlook reads the old bgcolor attribute more reliably than CSS; React types do not list it.
const bg = (color: string | undefined) => ({ bgcolor: color }) as object;

const fmt = (v: number) => v.toLocaleString("vi-VN");

/** Centred bars narrowing step by step: count inside the bar, conversion from the previous step on the right. */
function Funnel({ chart }: { chart: ReportBars }) {
  const max = Math.max(1, ...chart.rows.map((r) => r.values[0]!));
  return (
    <table style={{ borderCollapse: "collapse", width: "100%", fontFamily: FONT }}>
      <tbody>{chart.rows.map((r, i) => {
        const width = `${Math.max(12, Math.round((r.values[0]! / max) * 100))}%`;
        const color = FUNNEL[i % FUNNEL.length]!;
        return (
          <tr key={r.label}>
            <td width="24%" style={{ width: "24%", fontSize: 12, fontWeight: 700, color: NAVY, textAlign: "right", paddingRight: 8 }}>{r.label}</td>
            <td style={{ padding: "3px 0" }}>
              <table align="center" width={width} cellPadding={0} cellSpacing={0} style={{ width, margin: "0 auto", borderCollapse: "collapse" }}>
                <tbody><tr><td align="center" {...bg(color)} style={{ background: color, color: "#fff", textAlign: "center", fontSize: 15, fontWeight: 700, padding: "7px 0", fontFamily: FONT }}>{fmt(r.values[0]!)}</td></tr></tbody>
              </table>
            </td>
            <td width="14%" style={{ width: "14%", fontSize: 13, fontWeight: 700, color: "#2f5597", paddingLeft: 8 }}>{i === 0 ? "" : `↪ ${fmt(r.values[1]!)}%`}</td>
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

/** Round chart with the first slice's share in the middle; `legend` lists every slice beside it. */
function donutImage(chart: ReportBars, legend: boolean) {
  const values = chart.rows.map((r) => r.values[0]!);
  const total = values.reduce((a, b) => a + b, 0);
  const colors = chart.rows.length === 2 ? ["#00a651", "#d9d9d9"] : STACKED;
  return draw(legend ? 300 : 120, 120, (g) => {
    let from = -Math.PI / 2;
    values.forEach((v, i) => {
      const to = from + (total ? (v / total) * Math.PI * 2 : 0);
      g.beginPath(); g.arc(60, 60, 56, from, to); g.arc(60, 60, 35, to, from, true); g.closePath();
      g.fillStyle = colors[i]!; g.fill();
      from = to;
    });
    g.textAlign = "center"; g.fillStyle = colors[0]!; g.font = "bold 20px " + FONT;
    g.fillText(percent(values[0] ?? 0, total), 60, 60);
    if (!legend) return;
    g.textAlign = "left"; g.font = "12px " + FONT;
    chart.rows.forEach((r, i) => {
      const y = 60 - chart.rows.length * 11 + i * 22 + 11;
      g.fillStyle = colors[i]!; g.fillRect(128, y - 5, 10, 10);
      g.fillStyle = "#111"; g.fillText(`${r.label}: ${fmt(r.values[0]!)} (${percent(r.values[0]!, total)})`, 143, y);
    });
  });
}

/** Department names as drawn under an axis: the common prefix is dropped so they stay readable. */
const shortName = (name: string) => name.replace(/^PHÒNG KINH DOANH( GIẢI PHÁP CÔNG NGHỆ TỰ ĐỘNG HÓA)?\s*-\s*/i, "");

function lineImage(points: { label: string; value: number }[]) {
  const width = 440, height = 210, top = 20, base = 150;
  const max = Math.max(10, ...points.map((p) => p.value));
  return draw(width, height, (g) => {
    const step = (width - 20) / Math.max(1, points.length);
    const at = (i: number) => ({ x: 10 + step * i + step / 2, y: base - (points[i]!.value / max) * (base - top) });
    g.fillStyle = "#bfbfbf"; g.fillRect(8, base, width - 16, 1);
    g.strokeStyle = "#4472c4"; g.lineWidth = 2; g.beginPath();
    points.forEach((_, i) => (i ? g.lineTo(at(i).x, at(i).y) : g.moveTo(at(i).x, at(i).y)));
    g.stroke();
    g.textAlign = "center";
    points.forEach((p, i) => {
      const { x, y } = at(i);
      g.fillStyle = "#4472c4"; g.beginPath(); g.arc(x, y, 3, 0, Math.PI * 2); g.fill();
      g.fillStyle = "#111"; g.font = "11px " + FONT; g.fillText(p.value + "%", x, y - 10);
      g.fillStyle = "#333"; g.font = "9px " + FONT;
      wrap(g, shortName(p.label), step - 2).slice(0, 5).forEach((line, k) => g.fillText(line, x, base + 10 + k * 11));
    });
  });
}

/**
 * The value funnel as the SYS dashboard draws it: one tapered block per step (width follows the value, never thinner than a third),
 * the figure inside, and "Bước n" with its name on the right behind a thin leader line. Drawn to PNG so it survives copy to Word/Outlook.
 */
function stepFunnelImage(chart: ReportBars, show: (v: number) => string, totalText: string, solutions?: ReportBars) {
  const width = solutions ? 720 : 460, block = 38, gap = 3, top = solutions ? 30 : 8, n = chart.rows.length, height = top + n * (block + gap) + 30;
  const centre = solutions ? 150 : 130, widest = solutions ? 280 : 250, labelX = solutions ? 320 : 280;
  const solX = 520, solMax = Math.max(1, ...(solutions?.rows.map((r) => r.values.reduce((a, b) => a + b, 0)) ?? [1]));
  const max = Math.max(1, ...chart.rows.map((r) => r.values[0]!));
  return draw(width, height, (g) => {
    chart.rows.forEach((r, i) => {
      const v = r.values[0]!;
      const f = (x: number) => widest * (0.28 + 0.72 * (x / max));
      const upper = f(v), lower = i + 1 < n ? f(chart.rows[i + 1]!.values[0]!) : upper * 0.93;
      const y = top + i * (block + gap);
      g.beginPath();
      g.moveTo(centre - upper / 2, y); g.lineTo(centre + upper / 2, y); g.lineTo(centre + lower / 2, y + block); g.lineTo(centre - lower / 2, y + block); g.closePath();
      g.fillStyle = STEP_COLORS[i % STEP_COLORS.length]!; g.fill();
      g.textAlign = "center"; g.font = "bold 14px " + FONT; g.fillStyle = STEP_DARK_TEXT.has(i) ? NAVY : "#fff";
      g.fillText(show(v), centre, y + block / 2);
      const mid = y + block / 2, edge = centre + widest / 2;
      g.strokeStyle = "#c9c9c9"; g.lineWidth = 1; g.beginPath(); g.moveTo(edge + 6, mid); g.lineTo(labelX - 8, mid); g.stroke();
      const cut = r.label.indexOf(": ");
      const head = cut > 0 ? r.label.slice(0, cut) : r.label, rest = cut > 0 ? r.label.slice(cut + 2) : "";
      g.textAlign = "left"; g.fillStyle = NAVY; g.font = "bold 12px " + FONT; g.fillText(head, labelX, mid - 8);
      g.fillStyle = "#555"; g.font = "10px " + FONT;
      wrap(g, rest, (solutions ? solX - 12 : width - 6) - labelX).slice(0, 2).forEach((line, k) => g.fillText(line, labelX, mid + 5 + k * 11));
      // the department's solutions on this step, split by state; a late one on a closing step (5-7) is flagged
      const sol = solutions?.rows[i]?.values;
      if (sol) {
        const total = sol.reduce((a, b) => a + b, 0), scale = (width - solX - 70) / solMax;
        let x = solX;
        sol.forEach((c, k) => {
          if (c <= 0) return;
          const w = Math.max(2, c * scale);
          g.fillStyle = STACKED[k]!; g.fillRect(x, mid - 9, w, 18);
          if (w >= 14) { g.textAlign = "center"; g.fillStyle = "#fff"; g.font = "bold 10px " + FONT; g.fillText(String(c), x + w / 2, mid); }
          x += w;
        });
        g.textAlign = "left"; g.font = "bold 12px " + FONT; g.fillStyle = NAVY;
        g.fillText(total === 0 ? "0 GP" : `${total} GP`, x + 6, mid);
        if (i >= FIRST_CLOSING_STEP && (sol[2] ?? 0) > 0) {
          g.strokeStyle = "#e3120b"; g.lineWidth = 2; g.strokeRect(solX - 3, mid - 13, x - solX + 6, 26);
          g.fillStyle = "#e3120b"; g.font = "bold 10px " + FONT; g.fillText("NGUY HIỂM", x + 6, mid + 12);
        }
      }
    });
    if (solutions) {
      g.textAlign = "left";
      let lx = labelX; g.font = "10px " + FONT;
      solutions.series.forEach((name, k) => { g.fillStyle = STACKED[k]!; g.fillRect(lx, 6, 9, 9); g.fillStyle = "#333"; g.fillText(name, lx + 12, 11); lx += g.measureText(name).width + 22; });
    }
    g.textAlign = "center"; g.fillStyle = "#0070c0"; g.font = "bold 13px " + FONT;
    g.fillText(totalText, width / 2, height - 14);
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

function columnImage(chart: ReportBars, width: number) {
  const stacked = chart.kind === "stacked";
  const colors = stacked ? STACKED : chart.series.length === 1 ? [TONE.green!] : SERIES;
  const max = Math.max(1, ...chart.rows.map((r) => (stacked ? r.values.reduce((a, b) => a + b, 0) : Math.max(...r.values))));
  const top = 50, base = 220, height = 300;
  return draw(width, height, (g) => {
    g.font = "11px " + FONT;
    let x = 8;
    if (chart.series.length > 1) chart.series.forEach((s, i) => {
      g.fillStyle = colors[i]!; g.fillRect(x, 8, 10, 10);
      g.fillStyle = "#111"; g.textAlign = "left"; g.fillText(s, x + 14, 13);
      x += g.measureText(s).width + 28;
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
        g.font = "11px " + FONT;
      } else {
        r.values.forEach((v, j) => {
          const left = middle - (bar * r.values.length) / 2 + bar * j;
          g.fillStyle = colors[j]!; g.fillRect(left, base - h(v), bar - 1, h(v));
          g.fillStyle = "#111"; g.fillText(fmt(v), left + bar / 2, base - h(v) - 8);
        });
      }
      g.fillStyle = "#333"; g.font = "10px " + FONT;
      wrap(g, shortName(r.label), group - 4).slice(0, 7).forEach((line, k) => g.fillText(line, middle, base + 12 + k * 12));
      g.font = "11px " + FONT;
    });
  });
}

const GREEN_TITLE: CSSProperties = { fontSize: 14, fontWeight: 700, color: "#00a651", textAlign: "center", fontFamily: FONT };
const PANEL: CSSProperties = { border: "1px solid #a9d18e", background: "#f3faee", borderRadius: 14, padding: 10, verticalAlign: "top", fontFamily: FONT };
const LAYOUT: CSSProperties = { borderCollapse: "separate", borderSpacing: 8, width: "100%", tableLayout: "fixed", fontFamily: FONT };

const picture = (src: string | null, alt: string, width: number, fallback: ReactNode) =>
  src ? <img src={src} alt={alt} width={width} style={{ maxWidth: "100%", height: "auto" }} /> : fallback;
const numbers = (chart: ReportBars) => (
  <table><tbody>{chart.rows.map((r) => <tr key={r.label}><td style={cell}>{r.label}</td>{r.values.map((v, i) => <td key={i} style={cell}>{fmt(v)}</td>)}</tr>)}</tbody></table>
);
const Donut = ({ chart, legend }: { chart: ReportBars | undefined; legend: boolean }) =>
  chart ? <>{picture(donutImage(chart, legend), chart.title, legend ? 300 : 120, numbers(chart))}</> : null;

/** One of the two SYS funnels (count or value in tỷ VNĐ); the numbers are the text alternative where there is no canvas. */
function StepFunnel({ chart, money, exactTotal, solutions }: { chart: ReportBars; money?: boolean; exactTotal?: string; solutions?: ReportBars }) {
  const show = (v: number) => money ? v.toLocaleString("vi-VN", { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + " tỷ" : fmt(v);
  const total = chart.rows.reduce((a, r) => a + r.values[0]!, 0);
  // the bars are rounded to 2 decimals, so their sum can differ by a few hundredths: the backend's exact total wins
  const totalText = money ? `Tổng giá trị: ${exactTotal ? exactTotal + " tỷ" : show(total)}` : `Tổng số lượng: ${fmt(total)} YCKH`;
  return (
    <div style={{ textAlign: "center" }}>
      {picture(stepFunnelImage(chart, show, totalText, solutions), chart.title, solutions ? 720 : 460,
        <table><tbody>{chart.rows.map((r, i) => <tr key={r.label}><td style={cell}>{r.label}</td><td style={cell}>{show(r.values[0]!)}</td>{solutions && <td style={cell}>{solutions.series.map((name, k) => `${name}: ${solutions.rows[i]?.values[k] ?? 0}`).join(" · ")}</td>}</tr>)}<tr><td style={cell} colSpan={2}><b>{totalText}</b></td></tr></tbody></table>)}
    </div>
  );
}

function Columns({ chart }: { chart: ReportBars | undefined }) {
  if (!chart) return null;
  return <><div style={GREEN_TITLE}>{chart.title}</div><div style={{ textAlign: "center" }}>{picture(columnImage(chart, 560), chart.title, 560, numbers(chart))}</div></>;
}

/** A row of coloured figure boxes; labels the report does not have are skipped. */
function Boxes({ section, labels }: { section: ReportSection; labels: string[] }) {
  const found = labels.map((l) => section.kpis.find((k) => k.label === l)).filter((k) => k !== undefined);
  if (!found.length) return null;
  return (
    <table cellPadding={0} cellSpacing={6} style={{ ...LAYOUT, borderSpacing: 6 }}>
      <tbody><tr>{found.map((k) => (
        <td key={k.label} {...bg(TONE[k.tone])} style={{ background: TONE[k.tone], color: "#fff", textAlign: "center", padding: "6px 2px", borderRadius: 8, fontFamily: FONT }}>
          <div style={{ fontSize: 11, color: "#fff" }}>{k.label}</div>
          <div style={{ fontSize: 22, fontWeight: 700, color: "#fff" }}>{k.value}</div>
        </td>
      ))}</tr></tbody>
    </table>
  );
}

const value = (section: ReportSection, label: string) => section.kpis.find((k) => k.label === label)?.value;

function Total({ label, text }: { label: string; text: string | undefined }) {
  if (text === undefined) return null;
  return <><div style={{ fontSize: 14, fontWeight: 700, color: NAVY }}>{label}</div><div style={{ fontSize: 56, fontWeight: 700, color: NAVY, lineHeight: 1.1 }}>{text}</div></>;
}

function Money({ label, text, color }: { label: string; text: string | undefined; color: string }) {
  if (text === undefined) return null;
  return (
    <table width="100%" cellPadding={0} cellSpacing={0} style={{ width: "100%", borderCollapse: "collapse", marginBottom: 6 }}>
      <tbody><tr><td align="center" {...bg(color)} style={{ background: color, color: "#fff", textAlign: "center", padding: "6px 4px", borderRadius: 8, fontFamily: FONT }}>
        <div style={{ fontSize: 11, color: "#fff" }}>{label}</div>
        <div style={{ fontSize: 16, fontWeight: 700, color: "#fff" }}>{text}</div>
      </td></tr></tbody>
    </table>
  );
}

/** Delayed list as in the workbook: at least seven rows so the two tables line up and causes can be typed in. */
function Delayed({ t, wide }: { t: ReportTable | undefined; wide?: boolean }) {
  if (!t) return null;
  const small: CSSProperties = { ...cell, fontSize: 10, padding: "3px 4px" };
  const rows = wide ? t.rows : [...t.rows, ...Array.from({ length: Math.max(0, 7 - t.rows.length) }, (_, i) => t.columns.map((_, j) => (j === 0 ? String(t.rows.length + i + 1) : "")))];
  const widths: Record<string, string> = { STT: "7%", "MÃ DA": "14%", "MÃ GP": "22%", PIC: "14%", "SỐ NGÀY TRỄ": "9%", "NGUYÊN NHÂN": "13%", "HÀNH ĐỘNG": "13%" };
  return (
    <table style={{ borderCollapse: "collapse", width: "100%", fontFamily: FONT }}>
      <thead>
        <tr><th colSpan={t.columns.length} {...bg("#00b0f0")} style={{ ...small, background: "#00b0f0", textAlign: "center" }}>{t.title}</th></tr>
        <tr>{t.columns.map((c) => <th key={c} {...bg("#fce4d6")} style={{ ...small, width: widths[c], background: "#fce4d6" }}>{c}</th>)}</tr>
      </thead>
      <tbody>{rows.map((r, i) => {
        const danger = r.includes("NGUY HIỂM");   // a late solution on a deal-closing step
        return <tr key={i}>{r.map((v, j) => <td key={j} {...(danger ? bg("#fde2e1") : {})} style={{ ...small, height: 22, wordBreak: "break-word", ...(danger ? { background: "#fde2e1" } : {}), ...(v === "NGUY HIỂM" ? { color: "#e3120b", fontWeight: 700 } : {}) }}>{v}</td>)}</tr>;
      })}</tbody>
    </table>
  );
}

/** Project stages as a row of arrows: how many projects are in each stage, how many are late and the longest delay. */
function Stages({ chart }: { chart: ReportBars | undefined }) {
  if (!chart) return null;
  const head: CSSProperties = { fontSize: 12, fontWeight: 700, color: NAVY, textAlign: "center", padding: "5px 2px", background: "#dbe5f1", border: "1px solid #8ea9c1" };
  const line = (label: string, i: number, color?: string) => (
    <tr key={label}>
      <td style={{ ...cell, fontSize: 10, padding: "3px 4px" }}>{label}</td>
      {chart.rows.map((r) => <td key={r.label} align="center" style={{ ...cell, textAlign: "center", fontWeight: 700, color }}>{fmt(r.values[i]!)}</td>)}
    </tr>
  );
  return (
    <table style={{ borderCollapse: "collapse", width: "100%", fontFamily: FONT }}>
      <thead><tr><th colSpan={chart.rows.length + 1} style={{ ...GREEN_TITLE, textAlign: "left", paddingBottom: 4 }}>{chart.title}</th></tr>
        <tr><th style={head} />{chart.rows.map((r) => <th key={r.label} style={head}>{r.label} ▶</th>)}</tr></thead>
      <tbody>{line("Dự án đang triển khai", 0)}{line("Dự án chậm tiến độ", 1, "#e3120b")}{line("Số ngày chậm (max)", 2, "#e3120b")}</tbody>
    </table>
  );
}

/**
 * The department's value funnel as the SYS dashboard shows it (steps 0-7, count and value), with the late solutions placed on each step.
 * Steps 5-7 decide whether a deal is closed, so a late solution there is marked "NGUY HIỂM".
 */
function ValueFunnel({ section }: { section: ReportSection }) {
  const count = section.charts.find((c) => c.kind === "funnel" && c.title.startsWith("Phễu số lượng"));
  const money = section.charts.find((c) => c.kind === "funnel" && c.title.startsWith("Phễu giá trị"));
  const perStep = section.charts.find((c) => c.kind === "stacked");
  return (
    <table style={LAYOUT}><colgroup><col width="61%" /><col width="39%" /></colgroup><tbody>
      <tr><td colSpan={2} style={PANEL}>
        <div style={{ fontSize: 15, fontWeight: 700, color: NAVY, textAlign: "center", marginBottom: 4 }}>{section.title}</div>
        <Boxes section={section} labels={["Tổng số YCKH (phễu)", "Tổng giá trị (tỷ VNĐ)", "YCKH ở bước chốt (5–7)", "GP trễ (thuộc YCKH trong phễu)", "GP trễ ở bước chốt (5–7)", "Giá trị YCKH có GP trễ ở bước chốt (tỷ VNĐ)"]} />
      </td></tr>
      <tr>
        <td width="61%" style={PANEL}>{count && <><div style={GREEN_TITLE}>{count.title} và giải pháp theo bước</div><StepFunnel chart={count} solutions={perStep} /></>}</td>
        <td width="39%" style={PANEL}>{money && <><div style={GREEN_TITLE}>{money.title}</div><StepFunnel chart={money} money exactTotal={section.kpis.find((k) => k.label === "Tổng giá trị (tỷ VNĐ)")?.value} /></>}</td>
      </tr>
      <tr><td colSpan={2} style={PANEL}><Delayed t={section.tables[0]} wide /></td></tr>
      <tr><td colSpan={2} style={PANEL}><Delayed t={section.tables[1]} wide /></td></tr>
    </tbody></table>
  );
}

/** Same arrangement as the "ONE PAGE RP" sheet: projects and solutions side by side, then requirements, then the department charts. */
export function ReportBody({ report }: { report: OnePageReport }) {
  const [da, gp, yc] = report.sections;
  const find = (s: ReportSection | undefined, kind: string) => s?.charts.find((c) => (c.kind ?? "column") === kind);
  const funnel = find(yc, "funnel");
  const byDept = find(yc, "column");
  // share of each sales department's requirements that reached a quotation (series 4 of the department chart)
  const quoted = byDept?.rows.filter((r) => r.values[0]! > 0).map((r) => ({ label: r.label, value: Math.round((100 * (r.values[3] ?? 0)) / r.values[0]!) })) ?? [];
  const extra = report.sections.find((x) => x.title === "VẤN ĐỀ VÀ ỨNG DỤNG");
  const pipe = report.sections.find((x) => x.title.startsWith("PHỄU GIÁ TRỊ"));
  const max = gp && value(gp, "Số ngày trễ max");
  return (
    <div style={{ fontFamily: FONT, color: "#111", background: "#fff", minWidth: 1100 }}>
      <div style={{ fontSize: 22, fontWeight: 700, color: NAVY, textAlign: "center" }}>{report.title}</div>
      <div style={{ fontSize: 13, margin: "0 8px 4px" }}><b>Tuần: {report.week}</b> &nbsp;·&nbsp; Ngày: {report.today}</div>

      <table style={LAYOUT}><tbody>
        <tr>
          <td width="50%" style={PANEL}>{da && <>
            <table width="100%" style={{ width: "100%", borderCollapse: "collapse", tableLayout: "fixed" }}><tbody><tr>
              <td width="27%" style={{ textAlign: "center" }}><Total label="Tổng số DA" text={value(da, "Tổng số DA")} /></td>
              <td width="45%" style={{ padding: "0 6px" }}>
                <Money label="Giá trị bán (chưa VAT)" text={value(da, "Giá trị bán (chưa VAT)")} color="#00a651" />
                <Money label="Doanh thu ghi nhận" text={value(da, "Doanh thu ghi nhận")} color="#0070c0" />
              </td>
              <td width="28%" style={{ textAlign: "center" }}><Donut chart={find(da, "donut")} legend={false} /></td>
            </tr></tbody></table>
            <Boxes section={da} labels={["Hoàn thành kế hoạch", "Đang thực hiện", "DA có việc trễ", "Số ngày trễ max"]} />
          </>}</td>
          <td width="50%" style={PANEL}>{gp && <>
            <table width="100%" style={{ width: "100%", borderCollapse: "collapse", tableLayout: "fixed" }}><tbody><tr>
              <td width="24%" style={{ textAlign: "center" }}><Total label="Tổng số GP" text={value(gp, "Tổng số GP")} /></td>
              <td width="56%" style={{ textAlign: "center" }}><Donut chart={find(gp, "donut")} legend /></td>
              <td width="20%" align="center" style={{ textAlign: "center" }}>{max !== undefined && <>
                <div style={{ fontSize: 13, fontWeight: 700, color: NAVY }}>Số ngày trễ max</div>
                <table align="center" width={70} cellPadding={0} cellSpacing={0} style={{ margin: "4px auto", borderCollapse: "separate" }}><tbody><tr>
                  <td width={70} height={70} align="center" {...bg("#e3120b")} style={{ width: 70, height: 70, borderRadius: 35, background: "#e3120b", color: "#fff", fontSize: 26, fontWeight: 700, textAlign: "center" }}>{max}</td>
                </tr></tbody></table>
              </>}</td>
            </tr></tbody></table>
            <Boxes section={gp} labels={["Hoàn thành", "Đang triển khai", "Trễ", "Sắp đến hạn (≤ 2 ngày)", "GP bắt đầu trong tuần"]} />
          </>}</td>
        </tr>
        <tr>
          <td style={{ verticalAlign: "top" }}><Delayed t={da?.tables[0]} /></td>
          <td style={{ verticalAlign: "top" }}><Delayed t={gp?.tables[0]} /></td>
        </tr>
      </tbody></table>

      {yc && <table style={LAYOUT}><tbody><tr><td style={PANEL}>
        <table width="100%" style={{ width: "100%", borderCollapse: "collapse", tableLayout: "fixed" }}><tbody><tr>
          <td width="16%" style={{ textAlign: "center", verticalAlign: "top" }}>
            <Total label="Tổng số YCKH" text={value(yc, "Tổng số YCKH")} />
            <div style={{ fontSize: 12, fontWeight: 700, color: "#0070c0", marginTop: 8 }}>Tỉ lệ chốt BG</div>
            <Donut chart={find(yc, "donut")} legend={false} />
          </td>
          <td width="38%" style={{ verticalAlign: "top" }}>
            {quoted.length > 0 && <>
              <div style={GREEN_TITLE}>TỈ LỆ CHUYỂN ĐỔI YCKH SANG BÁO GIÁ</div>
              {picture(lineImage(quoted), "Tỉ lệ chuyển đổi YCKH sang báo giá", 440,
                <table><tbody>{quoted.map((q) => <tr key={q.label}><td style={cell}>{q.label}</td><td style={cell}>{q.value}%</td></tr>)}</tbody></table>)}
            </>}
          </td>
          <td width="46%" style={{ verticalAlign: "middle" }}>{funnel && <Funnel chart={funnel} />}</td>
        </tr></tbody></table>
        <Boxes section={yc} labels={["Đã có GP", "Đã chốt GP", "Đã có BG", "Đã chốt BG"]} />
      </td></tr></tbody></table>}

      {pipe && <ValueFunnel section={pipe} />}

      {find(da, "stages") && <table style={LAYOUT}><tbody><tr><td style={PANEL}><Stages chart={find(da, "stages")} /></td></tr></tbody></table>}

      <table style={LAYOUT}><tbody>
        <tr>
          <td width="50%" style={PANEL}><Columns chart={da?.charts.find((c) => c.kind !== "donut" && c.kind !== "stages" && !c.title.startsWith("Doanh thu"))} /></td>
          <td width="50%" style={{ ...PANEL, textAlign: "center" }}>{da && (da.charts.find((c) => c.title.startsWith("Doanh thu"))
            ? <Columns chart={da.charts.find((c) => c.title.startsWith("Doanh thu"))} />
            : <><div style={{ ...GREEN_TITLE, color: "#0070c0" }}>Doanh thu theo phòng kinh doanh</div><div style={{ fontSize: 14, color: "#7f7f7f", paddingTop: 110 }}>{value(da, "Doanh thu ghi nhận")}</div></>)}</td>
        </tr>
        <tr>
          <td style={PANEL}><Columns chart={byDept} /></td>
          <td style={PANEL}><Columns chart={find(gp, "stacked")} /></td>
        </tr>
      </tbody></table>

      {extra && extra.tables.map((t) => <div key={t.title} style={{ margin: "8px 8px 0" }}><Delayed t={t} wide /></div>)}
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
      {r?.warnings?.map((w) => <p key={w} role="alert" className="error-text">{w}</p>)}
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
