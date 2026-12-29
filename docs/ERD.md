# ERD WorkSpace: bản đề xuất v0.1 (chưa được nhóm duyệt)

Thiết kế lại từ SRS v0.3.0 và Đề cương (19/12/2026), vì nhóm chưa có file ERD. Gồm **30 bảng** PostgreSQL, multi-tenant,
chia theo module backend, vẽ thành 6 sơ đồ (A đến F). Khi nhóm đã có ERD riêng thì ERD đó thắng; file này chỉ là điểm xuất phát để code P0.

## 1. Quy ước chung

- Khóa chính `id` kiểu `uuid` (sinh bằng `Guid.CreateVersion7()`, tăng dần theo thời gian). Mọi bảng có `created_at`, `updated_at`
  (`timestamptz`, UTC). Riêng `system_settings` dùng khóa chữ `key`.
- Tên bảng và cột `snake_case`, tên bảng số nhiều. Giá trị liệt kê (enum) lưu dạng **chữ** (`text`), không lưu số.
- **Cột `organization_id`** có ở MỌI bảng nghiệp vụ (cả bảng con như `tasks`, `messages`) để lọc tenant bằng một điều kiện và
  đánh chỉ mục `(organization_id, ...)`. Giá trị này phải bằng `organization_id` của bản ghi cha: ứng dụng kiểm tra khi ghi.
  Bảng **không** thuộc một tổ chức: `users`, `user_external_logins`, `refresh_tokens`, `user_tokens`, `organizations`,
  `system_settings`; `audit_logs` có `organization_id` được phép rỗng.
- Một người dùng có thể thuộc nhiều tổ chức (qua `organization_members`).
- Quan hệ cùng module vẽ bằng nét liền `--`; quan hệ **giữa các module** vẽ nét đứt `..` (chỉ lưu Id, không có navigation
  property giữa module; xem quyết định D3).
- Xóa mềm (`deleted_at`) chỉ dùng cho `messages`, `task_comments`, `files`. Các bảng khác xóa thật hoặc đổi trạng thái.
- Sổ `ai_usage_ledger` và `audit_logs` chỉ thêm, không sửa/xóa; sai thì thêm dòng điều chỉnh.

## 2. Danh sách 30 bảng theo module

| Module | Bảng |
|---|---|
| Identity (4) | `users`, `user_external_logins`, `refresh_tokens`, `user_tokens` |
| Organizations (3) | `organizations`, `organization_members`, `organization_invitations` |
| Tasks (6) | `projects`, `project_members`, `board_columns`, `tasks`, `task_comments`, `task_activities` |
| Chat (3) | `conversations`, `conversation_members`, `messages` |
| Documents (2) | `folders`, `files` |
| Notifications (2) | `notifications`, `calendar_events` |
| Meetings (6) | `meetings`, `meeting_participants`, `meeting_recordings`, `transcript_segments`, `meeting_minutes`, `meeting_action_items` |
| Quota (2) | `ai_api_keys`, `ai_usage_ledger` |
| Admin (2) | `system_settings`, `audit_logs` |

## 3. Sơ đồ A: Tài khoản và tổ chức (UC-01..12)

```mermaid
erDiagram
    users {
        uuid id PK
        text email UK "chữ thường"
        text full_name
        text password_hash "rỗng nếu chỉ dùng Google"
        text avatar_url
        text ui_language "vi hoặc en"
        text spoken_language "ngôn ngữ nói mặc định"
        boolean is_active "System Admin khóa hoặc mở"
        boolean is_system_admin
        timestamptz last_login_at
        timestamptz created_at
        timestamptz updated_at
    }
    user_external_logins {
        uuid id PK
        uuid user_id FK
        text provider "Google"
        text provider_subject
        timestamptz created_at
        timestamptz updated_at
    }
    refresh_tokens {
        uuid id PK
        uuid user_id FK
        text token_hash UK
        uuid family_id "nhóm xoay vòng"
        timestamptz expires_at
        timestamptz revoked_at
        uuid replaced_by_token_id
        timestamptz created_at
        timestamptz updated_at
    }
    user_tokens {
        uuid id PK
        uuid user_id FK
        text purpose "PasswordResetOtp"
        text code_hash
        int attempt_count
        timestamptz expires_at
        timestamptz consumed_at
        timestamptz created_at
        timestamptz updated_at
    }
    organizations {
        uuid id PK
        text name
        text slug UK
        boolean is_active
        uuid created_by_user_id
        timestamptz created_at
        timestamptz updated_at
    }
    organization_members {
        uuid id PK
        uuid organization_id FK
        uuid user_id FK
        text role "Owner, Admin hoặc Member"
        text status "Active hoặc Suspended"
        timestamptz joined_at
        timestamptz created_at
        timestamptz updated_at
    }
    organization_invitations {
        uuid id PK
        uuid organization_id FK
        text email
        text role
        text token_hash UK
        uuid invited_by_user_id
        timestamptz expires_at
        timestamptz accepted_at
        timestamptz revoked_at
        timestamptz created_at
        timestamptz updated_at
    }

    users ||--o{ user_external_logins : "có"
    users ||--o{ refresh_tokens : "có"
    users ||--o{ user_tokens : "có"
    organizations ||--o{ organization_members : "có"
    organizations ||--o{ organization_invitations : "mời"
    users ||..o{ organization_members : "thuộc"
```

## 4. Sơ đồ B: Dự án và công việc (UC-13..20)

```mermaid
erDiagram
    projects {
        uuid id PK
        uuid organization_id FK
        text name
        text code "mã ngắn, duy nhất trong tổ chức"
        text description
        text status "Active hoặc Archived"
        uuid created_by_user_id
        timestamptz created_at
        timestamptz updated_at
    }
    project_members {
        uuid id PK
        uuid organization_id FK
        uuid project_id FK
        uuid user_id
        text role "Manager hoặc Member"
        timestamptz created_at
        timestamptz updated_at
    }
    board_columns {
        uuid id PK
        uuid organization_id FK
        uuid project_id FK
        text name
        int position
        boolean is_done "cột hoàn thành"
        timestamptz created_at
        timestamptz updated_at
    }
    tasks {
        text review_status "None, Pending, Returned, Approved"
        text submission_note
        uuid submitted_by_user_id
        timestamptz submitted_at
        text return_reason
        uuid id PK
        uuid organization_id FK
        uuid project_id FK
        uuid column_id FK
        uuid parent_task_id FK "công việc con"
        text title
        text description
        uuid assignee_user_id
        uuid reporter_user_id
        text priority "Low, Medium, High hoặc Urgent"
        date due_date
        numeric position "thứ tự trong cột"
        timestamptz completed_at
        uuid source_action_item_id "tạo từ biên bản AI"
        int version "khóa lạc quan khi kéo thả"
        timestamptz created_at
        timestamptz updated_at
    }
    task_comments {
        uuid id PK
        uuid organization_id FK
        uuid task_id FK
        uuid author_user_id
        text body
        timestamptz edited_at
        timestamptz deleted_at
        timestamptz created_at
        timestamptz updated_at
    }
    task_activities {
        uuid id PK
        uuid organization_id FK
        uuid task_id FK
        uuid actor_user_id
        text action
        jsonb changes_json
        timestamptz created_at
        timestamptz updated_at
    }

    projects ||--o{ project_members : "có"
    projects ||--o{ board_columns : "có"
    projects ||--o{ tasks : "có"
    board_columns ||--o{ tasks : "chứa"
    tasks ||--o{ tasks : "công việc con"
    tasks ||--o{ task_comments : "có"
    tasks ||--o{ task_activities : "lịch sử"
    users ||..o{ project_members : "tham gia"
    users ||..o{ tasks : "được giao"
```

## 5. Sơ đồ C: Chat, tài liệu, thông báo, lịch (UC-21..27)

```mermaid
erDiagram
    conversations {
        uuid id PK
        uuid organization_id FK
        text kind "Project hoặc Direct"
        uuid project_id "rỗng nếu chat 1-1"
        text name
        text direct_key UK "băm cặp 2 người, chống trùng"
        timestamptz created_at
        timestamptz updated_at
    }
    conversation_members {
        uuid id PK
        uuid organization_id FK
        uuid conversation_id FK
        uuid user_id
        timestamptz last_read_at
        timestamptz created_at
        timestamptz updated_at
    }
    messages {
        uuid id PK
        uuid organization_id FK
        uuid conversation_id FK
        uuid sender_user_id
        text body
        uuid reply_to_message_id FK
        timestamptz edited_at
        timestamptz deleted_at
        timestamptz created_at
        timestamptz updated_at
    }
    folders {
        uuid id PK
        uuid organization_id FK
        uuid project_id
        uuid parent_folder_id FK
        text name
        uuid created_by_user_id
        timestamptz created_at
        timestamptz updated_at
    }
    files {
        uuid id PK
        uuid organization_id FK
        uuid project_id
        uuid folder_id FK "kho tài liệu"
        uuid task_id "đính kèm công việc"
        uuid message_id "đính kèm tin nhắn"
        text file_name
        text content_type
        bigint size_bytes
        text storage_key UK "khóa trong kho đối tượng"
        uuid uploaded_by_user_id
        timestamptz deleted_at
        timestamptz created_at
        timestamptz updated_at
    }
    notifications {
        uuid id PK
        uuid organization_id FK
        uuid user_id
        text kind
        jsonb data_json
        timestamptz read_at
        timestamptz created_at
        timestamptz updated_at
    }
    calendar_events {
        uuid id PK
        uuid organization_id FK
        uuid project_id
        uuid meeting_id
        text title
        text description
        timestamptz starts_at
        timestamptz ends_at
        uuid created_by_user_id
        timestamptz created_at
        timestamptz updated_at
    }

    conversations ||--o{ conversation_members : "có"
    conversations ||--o{ messages : "có"
    messages ||--o{ messages : "trả lời"
    folders ||--o{ folders : "thư mục con"
    folders ||--o{ files : "chứa"
    projects ||..o{ conversations : "kênh dự án"
    projects ||..o{ folders : "có"
    tasks ||..o{ files : "đính kèm"
    messages ||..o{ files : "đính kèm"
    meetings ||..o{ calendar_events : "lên lịch"
```

## 6. Sơ đồ D: Họp trực tuyến và biên bản AI (UC-28..40)

```mermaid
erDiagram
    meetings {
        uuid id PK
        uuid organization_id FK
        uuid project_id
        text title
        uuid host_user_id
        text status "Scheduled, Live, Ended hoặc Cancelled"
        timestamptz scheduled_at
        timestamptz started_at
        timestamptz ended_at
        int max_participants "mặc định 8"
        text sfu_room_id
        boolean recording_enabled
        boolean ai_enabled
        text ai_provider "GeminiLive"
        jsonb target_languages_json
        int ai_quota_seconds "mặc định 1800"
        int ai_used_seconds
        timestamptz ai_quota_warned_at "đạt 80 phần trăm"
        timestamptz created_at
        timestamptz updated_at
    }
    meeting_participants {
        uuid id PK
        uuid organization_id FK
        uuid meeting_id FK
        uuid user_id
        text role "Host hoặc Participant"
        text spoken_language
        text target_language
        boolean voice_translation_enabled
        boolean subtitle_enabled
        boolean recording_consent
        timestamptz consent_at
        timestamptz joined_at
        timestamptz left_at
        timestamptz created_at
        timestamptz updated_at
    }
    meeting_recordings {
        uuid id PK
        uuid organization_id FK
        uuid meeting_id FK
        uuid participant_id FK
        text storage_key UK "chỉ track gốc"
        int duration_seconds
        timestamptz expires_at "mặc định sau 30 ngày"
        timestamptz deleted_at
        timestamptz created_at
        timestamptz updated_at
    }
    transcript_segments {
        uuid id PK
        uuid organization_id FK
        uuid meeting_id FK
        uuid participant_id FK "người nói"
        uuid recording_id FK
        int start_ms
        int end_ms
        text language
        text body
        timestamptz created_at
        timestamptz updated_at
    }
    meeting_minutes {
        uuid id PK
        uuid organization_id FK
        uuid meeting_id FK "1 biên bản mỗi cuộc họp"
        text summary
        text status "Draft, Approved hoặc Rejected"
        uuid approved_by_user_id
        timestamptz approved_at
        timestamptz generated_at
        timestamptz created_at
        timestamptz updated_at
    }
    meeting_action_items {
        uuid id PK
        uuid organization_id FK
        uuid minutes_id FK
        uuid source_segment_id FK "trích dẫn nguồn"
        text title
        text description
        uuid suggested_assignee_user_id
        date due_date
        text status "Proposed, Approved hoặc Rejected"
        uuid created_task_id "task đã tạo khi duyệt"
        uuid decided_by_user_id
        timestamptz decided_at
        timestamptz created_at
        timestamptz updated_at
    }

    meetings ||--o{ meeting_participants : "có"
    meetings ||--o{ meeting_recordings : "ghi âm"
    meetings ||--o{ transcript_segments : "chép lời"
    meetings ||--o| meeting_minutes : "biên bản"
    meeting_participants ||--o{ meeting_recordings : "track gốc"
    meeting_participants ||--o{ transcript_segments : "nói"
    meeting_recordings ||--o{ transcript_segments : "từ bản ghi"
    meeting_minutes ||--o{ meeting_action_items : "đề xuất"
    transcript_segments ||--o{ meeting_action_items : "nguồn trích"
    tasks ||..o| meeting_action_items : "tạo từ"
```

## 7. Sơ đồ E: API key BYOK và hạn mức AI (UC-34..40)

```mermaid
erDiagram
    ai_api_keys {
        uuid id PK
        uuid organization_id FK
        uuid user_id
        text provider "Gemini"
        text encrypted_key
        text last4
        text status "Active, Revoked hoặc Invalid"
        timestamptz last_used_at
        timestamptz created_at
        timestamptz updated_at
    }
    ai_usage_ledger {
        uuid id PK
        uuid organization_id FK
        uuid user_id
        uuid api_key_id FK
        uuid meeting_id FK
        text usage_type "LiveVoice, STT, Translate hoặc TTS"
        int audio_in_seconds
        int audio_out_seconds
        int output_tokens
        timestamptz created_at
        timestamptz updated_at
    }

    ai_api_keys ||--o{ ai_usage_ledger : "dùng key"
    meetings ||--o{ ai_usage_ledger : "tiêu thụ"
```

Bộ đếm hạn mức nằm ở `meetings` (`ai_quota_seconds`, `ai_used_seconds`), xem quyết định D4.

## 8. Sơ đồ F: Quản trị (UC-41..43)

```mermaid
erDiagram
    system_settings {
        text key PK "ví dụ ai.default_quota_seconds"
        jsonb value_json
        uuid updated_by_user_id
        timestamptz created_at
        timestamptz updated_at
    }
    audit_logs {
        uuid id PK
        uuid organization_id "rỗng nếu thao tác hệ thống"
        uuid actor_user_id
        text action
        text entity_type
        uuid entity_id
        jsonb data_json
        text ip_address
        timestamptz created_at
        timestamptz updated_at
    }
```

Khóa gợi ý của `system_settings`: `ai.default_quota_seconds` (1800), `ai.emergency_disabled` (công tắc khẩn cấp),
`recording.retention_days` (30), `ai.warn_percent` (80).

## 9. Ràng buộc duy nhất và chỉ mục quan trọng

| Bảng | Ràng buộc / chỉ mục |
|---|---|
| `users` | duy nhất `email` (so sánh chữ thường) |
| `user_external_logins` | duy nhất `(provider, provider_subject)` |
| `refresh_tokens` | duy nhất `token_hash`; chỉ mục `(user_id)`, `(family_id)` |
| `organizations` | duy nhất `slug` |
| `organization_members` | duy nhất `(organization_id, user_id)` |
| `organization_invitations` | duy nhất `token_hash`; chỉ mục `(organization_id, email)` |
| `projects` | duy nhất `(organization_id, code)` |
| `project_members` | duy nhất `(project_id, user_id)` |
| `board_columns` | duy nhất `(project_id, position)` hoặc chỉ mục thường nếu cho phép đổi chỗ tạm |
| `tasks` | chỉ mục `(organization_id, project_id, column_id, position)`, `(organization_id, assignee_user_id)` |
| `conversations` | duy nhất `direct_key` (chỉ khi khác rỗng) |
| `conversation_members` | duy nhất `(conversation_id, user_id)` |
| `messages` | chỉ mục `(conversation_id, created_at)` |
| `files` | duy nhất `storage_key`; chỉ mục `(organization_id, project_id, folder_id)` |
| `notifications` | chỉ mục `(user_id, read_at, created_at)` |
| `meeting_participants` | duy nhất `(meeting_id, user_id)` |
| `meeting_minutes` | duy nhất `meeting_id` |
| `transcript_segments` | chỉ mục `(meeting_id, start_ms)` |
| `ai_api_keys` | duy nhất `(user_id, provider)` khi `status = Active` (chỉ mục một phần) |
| `ai_usage_ledger` | chỉ mục `(organization_id, user_id, created_at)`, `(meeting_id)` |
| Mọi bảng nghiệp vụ | chỉ mục dẫn đầu bằng `organization_id` cho các truy vấn thường dùng |

Ràng buộc kiểm tra (CHECK): `files` chỉ gắn vào **tối đa một** trong ba: `folder_id`, `task_id`, `message_id`;
`ai_used_seconds >= 0`; `meetings.max_participants` từ 2 đến 8.

## 10. Quyết định cần nhóm duyệt

| Mã | Quyết định | Đề xuất | Phương án khác |
|---|---|---|---|
| D1 | Kiểu khóa chính | `uuid` bản v7 (tăng theo thời gian) | `bigint` tự tăng như HobbyShop (gọn hơn nhưng lộ số lượng, khó gộp dữ liệu) |
| D2 | Enum | Lưu chữ (`text`) | Bảng tra cứu hoặc kiểu enum của PostgreSQL |
| D3 | Khóa ngoại giữa các module | Chỉ lưu Id, không navigation giữa module; FK cùng module khai báo đầy đủ; toàn vẹn liên module do ứng dụng kiểm tra | Khai báo FK DB cho cả liên module (an toàn hơn nhưng các module phải biết kiểu của nhau) |
| D4 | Nơi giữ bộ đếm hạn mức | Cột `ai_quota_seconds`, `ai_used_seconds` trên `meetings` (đúng "30 phút/cuộc họp") | Tính theo key BYOK: thêm bộ đếm vào `ai_api_keys` (SRS đang ghi cả hai cách, cần nhóm chốt) |
| D5 | Tệp đính kèm | Một bảng `files` dùng chung, gắn tới thư mục, công việc hoặc tin nhắn | Bảng đính kèm riêng cho từng loại (nhiều bảng hơn, chặt hơn) |
| D6 | Biên bản | Một biên bản mỗi cuộc họp; tạo lại thì ghi đè | Nhiều phiên bản biên bản (thêm cột `version`) |
| D7 | Phụ đề trực tiếp | Không lưu riêng; chỉ lưu bản chép lời chốt sau họp (`transcript_segments`) | Lưu cả phụ đề realtime để xem lại |
| D8 | Vai trò | Cấp tổ chức: `Owner`, `Admin`, `Member`; cấp dự án: `Manager`, `Member`; `Host` chỉ tồn tại trong cuộc họp; `System Admin` là cờ trên `users` | Bảng vai trò và quyền tách riêng (linh hoạt hơn, nhiều bảng hơn) |

## 11. Những gì ERD này CHƯA có (cố ý, vì SRS không yêu cầu hoặc để sau)

Nhãn/label và phụ thuộc giữa công việc, mốc thời gian (milestone), bảng tùy chỉnh thông báo theo kênh, lịch sử phiên bản tệp,
lưu phụ đề realtime, thanh toán, SSO SAML. Thêm khi có yêu cầu.
