# 15 – UI/UX DESIGN GUIDELINES

## Goal
Operational clarity, fast scanning, filters and drill-down. Avoid decorative dashboard without actionable details.

## Navigation
Tổng quan; Nhân sự; Dự án & Giải pháp; Công việc; Công việc trễ; Khối lượng; Thông báo; Báo cáo; Quản trị (admin).

## Landing pages
Department Head → department dashboard; Team Lead → team dashboard; Employee → personal dashboard; Admin → sync/health console, business data only if separately authorized.

## Visual patterns
KPI cards; tables for operational lists; charts for trends; detail pages/drawers; accessible status colors plus text/icon; no color-only meaning.

## Tables
Server pagination, sort, search, filters, sticky headers as useful, empty/loading/error/stale states, preserve filters on back navigation, show last sync, permission-controlled export.

## Vietnamese status labels
Chưa có hạn; Chưa đến hạn; Sắp đến hạn; Đến hạn hôm nay; Quá hạn; Hoàn thành đúng hạn; Hoàn thành trễ; Chưa đủ dữ liệu; Không xác định trạng thái nguồn.

Derived state must be visually distinct from original SYS status.

## Read-only affordances
No edit pencil, save button, inline editable cell, assignment or progress controls for SYS data. Label source fields “Dữ liệu từ SYS”. Local action may mark notification read. “Mở trên SYS” link only after URL and authorization verified.

## Accessibility
Keyboard access, contrast, responsive desktop/tablet/mobile browser, chart text equivalents, VN date/timezone.
