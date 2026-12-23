# STATUS RULES – PROVISIONAL (chờ Product Owner phê duyệt)

Phiên bản: `provisional-2026-12-02` (trả về trong `GET /api/sys/summary` → `ruleVersion`).
Lý do tồn tại: Product Owner cần thấy **việc nào trễ, việc nào đã xong, chưa xong**, trong khi ý nghĩa các mã `Status` của SYS chưa được xác nhận. Các quy tắc dưới đây **chỉ dùng ngày và tiến độ** SYS trả về, do backend tính (múi giờ `Asia/Ho_Chi_Minh`, qua `DueStateCalculator`), và hiển thị trên giao diện kèm lời giải thích. Mã thô của SYS vẫn hiển thị bên cạnh.

Không dùng: `InternalStatus`, `StatusLate`, chú thích trạng thái trong workflow n8n, số lượng việc trễ làm điểm hiệu suất.
Code: `Infrastructure/Sync/ProvisionalStatusRules.cs` · Test: `tests/…/StatusRulesTests.cs` (28 test).

## 1. Mục kế hoạch (plan item) – `GetListPlanByProjectId`
| Tình trạng | Điều kiện |
|---|---|
| **Hoàn thành** (`Completed`) | `DoneRatio ≥ 100` (không bao giờ bị tính quá hạn) |
| **Quá hạn** (`Overdue`) | chưa hoàn thành và `PlanDueDate` < hôm nay (giờ VN); kèm số ngày trễ |
| **Đến hạn hôm nay** (`DueToday`) | chưa hoàn thành và `PlanDueDate` = hôm nay |
| **Còn hạn** (`NotDue`) | chưa hoàn thành và `PlanDueDate` > hôm nay |
| **Chưa có ngày hạn** (`Unknown`) | chưa hoàn thành và không có `PlanDueDate` |
| **Không tính** (`Excluded`) | `Status = 4` |

Bằng chứng (dữ liệu thật, 1.335 mục): `Status` 1 ⇒ toàn bộ `DoneRatio = 0` (418 mục); `Status` 2 ⇒ trung bình 58% (12–100); `Status` 3 ⇒ trung bình 99% (678 mục; 10 mục < 100); `Status` 4 ⇒ toàn bộ 0% (102 mục, ý nghĩa **chưa rõ** nên loại khỏi trễ/xong).
Kết quả hiện tại: Hoàn thành 671 · Quá hạn 286 · Còn hạn 201 · Không tính 102 · Chưa có ngày hạn 74 · Đến hạn hôm nay 1.

## 2. Giải pháp
| Tình trạng | Điều kiện |
|---|---|
| **Hoàn thành** | SYS đã ghi `ActualDueDate`, hoặc `Status` = 4/5 (SYS đôi khi bỏ trống `ActualDueDate`: 46/49 và 46/47 giải pháp Status 4/5 có ngày; KTCN.GP.2026.1770 PO xác nhận đã xong 2026-12-23), hoặc yêu cầu khách hàng cha có `Status` = 2 (nhãn "Đã hoàn thành" trên SYS, PO xác nhận 2026-12-18; D-025). `StatusLate` luôn `false` ở mọi giải pháp nên không dùng |
| **Quá hạn** | chưa có `ActualDueDate` và `PlanDueDate` đã qua |
| **Đến hạn hôm nay / Còn hạn / Chưa có ngày hạn** | như trên |
| **Không tính** | `Status` 6 hoặc 7 (chú thích workflow: Hủy/Tạm dừng – **chưa xác nhận**) |

Bằng chứng: `Status` 3 (7 giải pháp) ⇒ cả 7 đã quá `PlanDueDate` và chưa có `ActualDueDate` (khớp chú thích "Trễ hoàn thành"); `Status` 4/5 ⇒ 93/97 có `ActualDueDate`. **Không khớp rõ:** `Status` 6 (187) có 84% có `ActualDueDate` — nên **không** xếp vào trễ.
Kết quả hiện tại: Hoàn thành 95 · Quá hạn 13 · Còn hạn 2 · Không tính 187.

## 3. Dự án (suy ra từ các mục kế hoạch)
`Có việc quá hạn` (≥ 1 mục quá hạn) › `Hoàn thành kế hoạch` (mọi mục được tính đều xong) › `Đang thực hiện` (có tiến độ > 0) › `Chưa bắt đầu` › `Chưa có kế hoạch` (không có mục nào) · `Không xác định` (chỉ có mục "Không tính").
Mục cha và mục con đều được đếm (SYS trả cả hai cấp, có thể đếm đôi).
Kết quả hiện tại: Có việc quá hạn 18 · Đang thực hiện 10 · Chưa có kế hoạch 4 · Hoàn thành kế hoạch 1 · Chưa bắt đầu 1.
Mã `Status`/`StatusReality` của dự án **không** cho thấy quy luật với ngày hay tiến độ nên **không** dùng.

## 4. Cần Product Owner xác nhận
1. "Hoàn thành" của mục kế hoạch = `DoneRatio ≥ 100` có đúng không? (10 mục `Status 3` có < 100%.)
2. Ý nghĩa `Status` 4 của mục kế hoạch (0% – hủy? tạm dừng?) và `Status` 6/7 của giải pháp.
3. "Hoàn thành" của giải pháp = có `ActualDueDate`? (hoặc dùng `Status 4/5`?)
4. Tình trạng dự án chính thức: giữ suy ra từ kế hoạch, hay có trường/mã chính thức của SYS (`Status`/`StatusReality` nghĩa gì)?
5. Có đếm cả mục cha lẫn mục con không?
6. Lịch nghỉ/ngày làm việc (D-012) – hiện đếm ngày lịch.
Khi được xác nhận, cập nhật `ProvisionalStatusRules`, đổi `Version` và ghi quyết định vào `03_DECISION_LOG.md`.
