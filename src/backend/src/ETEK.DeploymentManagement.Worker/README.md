# Background Worker

Dự kiến chứa sync scheduler, SYS sync jobs, overdue evaluator và notification dispatcher.
Các job phải idempotent, có checkpoint, retry bounded và không tạo tải vô hạn lên SYS.
