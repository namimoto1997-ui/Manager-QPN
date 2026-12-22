# Feature Specification: Chuẩn hóa & Chỉnh sửa Báo cáo QPN (QPN Report Standardizer)

**Feature Branch**: `001-qpn-report-standardizer`

**Created**: 2026-12-08

**Status**: Draft

**Input**: User description: "File báo cáo sẽ theo cấu trúc: 1. Trang tiêu đề, 2. Hiện trạng: Ảnh QPN, 3. Nguyên nhân, 4. Phương pháp xử lí tạm thời, 5. Nội dung cải tiến (có thể bao gồm nhiều slide), 6. Đối sách kiểm soát, 7. Hiệu quả cải tiến. Quy trình: Add file vào -> Bấm chuẩn hóa -> hiện preview của file sau khi chuẩn hóa, bên cạnh là tab sửa bổ sung theo từng phần theo 7 mục bên trên, đến phần nào thì hiện preview của phần đấy (AI sẽ phụ trách phân loại)."

## Clarifications

### Session 2026-12-08

- Q: Khi chuẩn hóa báo cáo sang cấu trúc 7 mục, hệ thống nên tạo lại toàn bộ slide theo một mẫu thiết kế chuẩn thống nhất hay giữ nguyên thiết kế gốc của từng slide và chỉ sắp xếp/tách lại? → A: Tạo lại slide theo một mẫu chuẩn thống nhất (trích xuất chữ, ảnh QPN, bảng biểu rồi đổ vào layout chuẩn 7 mục).
- Q: Với các báo cáo có chứa văn bản tiếng Hàn hoặc song ngữ Việt–Hàn (~17% dữ liệu thực tế), hệ thống nên xử lý ngôn ngữ như thế nào khi chuẩn hóa? → A: Giữ nguyên ngôn ngữ gốc từ file tải lên (bảo toàn Việt/Hàn/Anh), có thể bổ sung nút dịch tùy chọn.
- Q: Bộ phận phân loại AI khi chuẩn hóa báo cáo cần chạy hoàn toàn ngoại tuyến (offline) trên máy nội bộ hay được phép gửi nội dung sang dịch vụ AI trực tuyến qua mạng? → B: Linh hoạt: chạy được ngoại tuyến cục bộ (ưu tiên bảo mật nội bộ) và cho phép bật AI trực tuyến khi người dùng cung cấp khóa kết nối.
- Q: Ở phiên bản đầu tiên, quy trình làm việc cần xử lý từng file một với giao diện sửa & xem trước trực tiếp hay cần thêm chế độ chuẩn hóa hàng loạt nhiều file cùng lúc? → A: Xử lý từng file một (tập trung làm trọn vẹn luồng Add file -> Chuẩn hóa -> Preview & Sửa 7 tab -> Xuất `.pptx`).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Tải lên và Chuẩn hóa tự động báo cáo QPN (Priority: P1)

Người dùng (kỹ sư chất lượng / nhân sự tổng hợp báo cáo QPN) tải lên một file báo cáo đối sách QPN hiện có (`.pptx` với bố cục và số lượng slide không đồng nhất, thường 5–12 slide) và nhấn nút **Chuẩn hóa**. Hệ thống tự động đọc toàn bộ nội dung (văn bản, hình ảnh QPN, bảng biểu) trong file, sử dụng AI để phân loại và ánh xạ nội dung vào đúng cấu trúc chuẩn 7 mục, sau đó hiển thị bản xem trước (preview) của báo cáo đã chuẩn hóa.

**Why this priority**: Đây là giá trị cốt lõi của công cụ — biến một file báo cáo đối sách thô (nhiều biến thể bố cục, gộp mục, thiếu mục) thành cấu trúc 7 mục thống nhất chỉ với một thao tác.

**Independent Test**: Có thể kiểm thử độc lập bằng cách tải lên một file `.pptx` mẫu từ bộ dữ liệu thực tế (ví dụ báo cáo 6–8 slide có gộp mục Hiện trạng & Nguyên nhân), bấm **Chuẩn hóa**, và xác nhận toàn bộ nội dung/ảnh được phân bổ vào đúng 7 mục kèm bản xem trước hiển thị đầy đủ.

**Acceptance Scenarios**:

1. **Given** người dùng đang ở màn hình chính chưa có file nào, **When** người dùng chọn hoặc kéo-thả một file `.pptx` hợp lệ vào hệ thống, **Then** hệ thống hiển thị tên file, thông tin cơ bản (số slide, số ảnh/bảng phát hiện được) và kích hoạt nút **Chuẩn hóa**.
2. **Given** người dùng đã nạp một file `.pptx` hợp lệ, **When** người dùng nhấn **Chuẩn hóa**, **Then** hệ thống phân tích từng slide/khối nội dung, phân loại tự động vào 7 mục chuẩn (tách riêng mục 2 Hiện trạng và mục 3 Nguyên nhân nếu file gốc gộp chung; gộp hoặc giữ nhiều slide cho mục 5 Nội dung cải tiến), và hiển thị khu vực Preview tổng thể sau chuẩn hóa.
3. **Given** file đầu vào có các mục bị thiếu so với cấu trúc 7 mục chuẩn, **When** quá trình chuẩn hóa hoàn tất, **Then** hệ thống vẫn tạo đủ khung 7 mục và đánh dấu rõ mục nào chưa có dữ liệu từ file gốc để người dùng bổ sung.

---

### User Story 2 - Chỉnh sửa & Bổ sung theo 7 mục đồng bộ Preview (Priority: P1)

Sau khi chuẩn hóa, người dùng làm việc trên giao diện chia vùng: một bên là **bảng điều hướng/tab 7 mục** để sửa hoặc bổ sung nội dung, bên còn lại là **Preview trực tiếp** của đúng phần đang chọn. Khi người dùng chuyển sang tab của mục nào (1 đến 7), vùng Preview tự động chuyển và hiển thị đúng slide (hoặc danh sách slide đối với mục 5) của phần đó, đồng thời cập nhật tức thì mọi thay đổi người dùng nhập vào.

**Why this priority**: Phân loại tự động khó đạt 100% hoàn hảo ngay lập tức và báo cáo thực tế thường thiếu thông tin hoặc cần tinh chỉnh ảnh/chữ; luồng sửa theo từng phần đồng bộ Preview giúp người dùng rà soát và hoàn thiện báo cáo nhanh gấp nhiều lần so với sửa thủ công trên PowerPoint.

**Independent Test**: Có thể kiểm thử độc lập sau khi có dữ liệu đã phân loại: nhấp lần lượt qua 7 tab, kiểm tra Preview chuyển đúng slide tương ứng; sửa tiêu đề, thêm ảnh QPN ở mục 2 hoặc thêm slide cải tiến ở mục 5 và xác nhận Preview cập nhật ngay lập tức.

**Acceptance Scenarios**:

1. **Given** báo cáo đã được chuẩn hóa xong, **When** người dùng chọn một tab bất kỳ trong 7 mục (ví dụ: `3. Nguyên nhân`), **Then** biểu mẫu chỉnh sửa của mục đó mở ra và khung Preview tự động cuộn/chuyển đến đúng slide của `3. Nguyên nhân`.
2. **Given** người dùng đang ở tab `5. Nội dung cải tiến` có nhiều slide (ví dụ 3 slide), **When** người dùng chọn xem từng slide con, thêm slide cải tiến mới, hoặc xóa/sắp xếp lại slide trong mục 5, **Then** khung Preview cập nhật đúng slide con đang thao tác và giữ nguyên thứ tự trong cấu trúc 7 mục.
3. **Given** AI phân loại nhầm một khối nội dung/ảnh từ file gốc vào sai mục, **When** người dùng chọn chuyển khối nội dung/ảnh đó sang mục khác trong 7 mục, **Then** nội dung được di chuyển sang mục đích và cả hai tab nguồn/đích đều cập nhật Preview chính xác.
4. **Given** người dùng chỉnh sửa văn bản, thay/thêm ảnh QPN, hoặc sửa dữ liệu bảng trong một mục, **When** người dùng hoàn tất thao tác nhập/tải ảnh, **Then** Preview của phần đó phản ánh thay đổi theo thời gian thực.

---

### User Story 3 - Xuất file báo cáo đã chuẩn hóa (Priority: P2)

Khi đã kiểm tra và bổ sung xong cả 7 mục, người dùng xuất báo cáo thành file `.pptx` hoàn chỉnh theo đúng bố cục chuẩn 7 mục (giữ nguyên chất lượng hình ảnh QPN, bảng biểu và các slide nhiều trang của mục 5) để lưu trữ hoặc gửi nộp.

**Why this priority**: Hoàn thiện đầu cuối quy trình nghiệp vụ — báo cáo sau khi chuẩn hóa và chỉnh sửa phải dùng được ngay trong quy trình làm việc thực tế.

**Independent Test**: Có thể kiểm thử độc lập bằng cách nhấn nút **Xuất file** trên một báo cáo 7 mục đã hoàn thiện, mở file `.pptx` đầu ra và xác nhận thứ tự slide khớp 7 mục chuẩn, hình ảnh và chữ hiển thị đầy đủ, không bị chồng lấp hay mất nội dung.

**Acceptance Scenarios**:

1. **Given** người dùng đang xem báo cáo đã chuẩn hóa (dù đã sửa hay chưa sửa), **When** người dùng nhấn **Xuất file báo cáo**, **Then** hệ thống tạo và tải xuống file `.pptx` theo đúng cấu trúc 7 mục hiện tại trên Preview.
2. **Given** mục `5. Nội dung cải tiến` có N slide (N >= 1), **When** xuất file, **Then** file `.pptx` đầu ra chứa đầy đủ N slide của mục 5 theo đúng thứ tự trước khi chuyển sang mục `6. Đối sách kiểm soát`.

---

### User Story 4 - Xử lý đa ngôn ngữ và dữ liệu gốc phức tạp (Priority: P3)

Đối với các báo cáo thực tế có chứa song ngữ (Việt/Hàn hoặc tiếng Anh kỹ thuật), bảng biểu phức tạp, hoặc nhiều ảnh chú thích trong cùng một slide, hệ thống bảo toàn chính xác nội dung khi phân loại và cho phép người dùng giữ nguyên hoặc chỉnh sửa trực tiếp trên từng mục mà không làm mất định dạng cốt lõi.

**Why this priority**: Qua kiểm tra bộ dữ liệu thực tế (428 file), khoảng 17% file có chữ tiếng Hàn và 24% file có bảng biểu; hỗ trợ tốt nhóm này giúp công cụ dùng ổn định trên dữ liệu thật thay vì chỉ file mẫu đơn giản.

**Independent Test**: Nạp một file mẫu có bảng biểu và run chữ tiếng Hàn từ bộ dữ liệu thực tế, bấm Chuẩn hóa và kiểm tra không mất ô bảng, không lỗi font/ký tự ở Preview và file xuất ra.

**Acceptance Scenarios**:

1. **Given** file gốc có bảng biểu (table) hoặc ký tự tiếng Hàn/tiếng Việt có dấu, **When** hệ thống phân loại và chuẩn hóa, **Then** nội dung bảng và ký tự đa ngôn ngữ được giữ nguyên vẹn, không bị biến dạng ký tự trong Preview và khi xuất file.

### Edge Cases

- **File không hợp lệ hoặc bị hỏng**: Hệ thống từ chối file không phải `.pptx`, file vượt quá dung lượng `50 MB`, hoặc file trống/lỗi cấu trúc và hiển thị thông báo lỗi rõ ràng, không làm treo giao diện. Ảnh QPN tải lên bổ sung hỗ trợ `PNG/JPG/JPEG/WEBP` tối đa `10 MB/ảnh`.
- **File gốc có bố cục gộp mục**: Ví dụ `1. HIỆN TRẠNG & NGUYÊN NHÂN` nằm chung 1 slide (rất phổ biến trong dữ liệu thực tế); AI phải tách phần mô tả/ảnh lỗi sang mục 2 (`Hiện trạng: Ảnh QPN`) và phần phân tích nguyên nhân sang mục 3 (`Nguyên nhân`), hoặc cho phép người dùng tách nhanh nếu phân loại chưa tách hết.
- **File gốc thiếu hoàn toàn một hoặc nhiều mục**: Mục thiếu vẫn xuất hiện trong danh sách 7 tab với trạng thái "Chưa có dữ liệu / Cần bổ sung" và slide giữ chỗ rõ ràng trên Preview.
- **Mục 5 có số lượng slide lớn (ví dụ 4–10 slide) hoặc không có dữ liệu từ file gốc**: Tab mục 5 hỗ trợ điều hướng danh sách slide con; nếu file gốc không có slide cải tiến nào thì hệ thống vẫn khởi tạo 1 slide giữ chỗ (`status: missing`, luôn đảm bảo tối thiểu 1 slide trong mục) để người dùng nhập hoặc thêm các slide tiếp theo.
- **Độ tin cậy phân loại AI thấp**: Nếu một khối nội dung/slide có độ tin cậy phân loại dưới ngưỡng (`confidence < 0.45`), hệ thống xếp vào vùng "Chưa phân loại / Gợi ý" để người dùng gán thủ công vào một trong 7 mục thay vì âm thầm bỏ sót.
- **Ảnh QPN độ phân giải cao hoặc nhiều ảnh trên 1 slide**: Preview và file xuất phải tự co giãn vừa khung chuẩn, không tràn khung hoặc che khuất chữ.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Hệ thống PHẢI cho phép người dùng tải lên file báo cáo đầu vào định dạng `.pptx` (chọn file hoặc kéo-thả) và hiển thị thông tin tóm tắt file trước khi xử lý.
- **FR-002**: Hệ thống PHẢI cung cấp thao tác **Chuẩn hóa** để trích xuất toàn bộ slide, văn bản, hình ảnh và bảng biểu từ file đầu vào và chuyển qua bộ phân loại AI.
- **FR-003**: Bộ phân loại AI PHẢI ánh xạ nội dung trích xuất và tái tạo lại toàn bộ slide theo một mẫu thiết kế chuẩn thống nhất gồm 7 mục theo thứ tự cố định:
  1. Trang tiêu đề
  2. Hiện trạng: Ảnh QPN
  3. Nguyên nhân
  4. Phương pháp xử lí tạm thời
  5. Nội dung cải tiến (hỗ trợ 1 hoặc nhiều slide)
  6. Đối sách kiểm soát
  7. Hiệu quả cải tiến
- **FR-004**: Khi file gốc gộp nhiều nội dung vào một slide (như Hiện trạng + Nguyên nhân, hoặc Kiểm soát + Hiệu quả), hệ thống PHẢI hỗ trợ tách và gán từng phần vào đúng mục tương ứng trong 7 mục chuẩn.
- **FR-005**: Hệ thống PHẢI hiển thị giao diện làm việc gồm khu vực **Tab chỉnh sửa theo 7 mục** và khu vực **Preview kết quả chuẩn hóa** song song nhau.
- **FR-006**: Khi người dùng chọn một mục bất kỳ từ 1 đến 7 (hoặc một slide con trong mục 5), khu vực Preview PHẢI tự động chuyển sang hiển thị đúng slide của mục/phần đó.
- **FR-007**: Người dùng PHẢI có thể chỉnh sửa trực tiếp nội dung văn bản, thêm/thay thế/xóa hình ảnh QPN, và chỉnh sửa dữ liệu bảng trong từng mục; mọi thay đổi PHẢI phản ánh ngay trên Preview.
- **FR-008**: Tại mục `5. Nội dung cải tiến`, người dùng PHẢI có thể quản lý nhiều slide (thêm slide mới, xóa slide, sắp xếp lại thứ tự các slide trong mục 5).
- **FR-009**: Hệ thống PHẢI cho phép người dùng điều chỉnh kết quả phân loại của AI (di chuyển một khối nội dung/ảnh/slide từ mục này sang mục khác trong 7 mục, hoặc gán nội dung từ danh sách chưa phân loại).
- **FR-010**: Hệ thống PHẢI hiển thị chỉ báo trạng thái hoàn thiện cho từng mục trong 7 tab (ví dụ: đã có nội dung, cần bổ sung, vừa chỉnh sửa) để người dùng rà soát không bỏ sót.
- **FR-011**: Hệ thống PHẢI giữ nguyên ngôn ngữ gốc của văn bản (tiếng Việt, tiếng Anh, tiếng Hàn hoặc song ngữ) và bảng biểu từ file gốc khi chuẩn hóa, đồng thời có thể cung cấp tùy chọn dịch hỗ trợ cho người dùng nếu cần.
- **FR-012**: Hệ thống PHẢI cho phép xuất toàn bộ báo cáo đã chuẩn hóa thành file `.pptx` hoàn chỉnh theo đúng thứ tự 7 mục chuẩn (bao gồm toàn bộ slide con của mục 5).
- **FR-013**: Hệ thống PHẢI hỗ trợ chế độ phân loại linh hoạt: có khả năng hoạt động ngoại tuyến cục bộ (không gửi dữ liệu ra ngoài khi chưa cấu hình kết nối) và cho phép người dùng bật tùy chọn kết nối dịch vụ AI trực tuyến để nâng cao độ chính xác phân loại.

### Key Entities *(include if feature involves data)*

- **Báo cáo gốc (Source Report)**: File `.pptx` đầu vào; chứa tên file, kích thước, danh sách slide thô, các khối văn bản, hình ảnh và bảng biểu chưa chuẩn hóa.
- **Báo cáo chuẩn hóa (Standardized Report)**: Cấu trúc báo cáo đích sau phân loại; chứa siêu dữ liệu chung (tên model, mã lỗi, ngày báo cáo, nhà cung cấp) và danh sách 7 mục chuẩn theo thứ tự cố định.
- **Mục báo cáo (Report Section)**: Một trong 7 phần chuẩn (1..7); chứa trạng thái dữ liệu (đã có / thiếu / cần kiểm tra), và một hoặc nhiều **Slide chuẩn hóa** (riêng các mục 1, 2, 3, 4, 6, 7 mặc định 1 slide chuẩn; mục 5 cho phép N slide).
- **Khối nội dung (Content Block)**: Thành phần dữ liệu được trích xuất hoặc người dùng thêm mới (đoạn văn bản, hình ảnh QPN kèm chú thích, hoặc bảng biểu), có gắn nhãn phân loại AI và độ tin cậy để hỗ trợ rà soát/di chuyển giữa các mục.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Người dùng có thể tải lên một file báo cáo QPN điển hình (6–8 slide) và nhận được bản Preview chuẩn hóa 7 mục trong vòng dưới 15 giây.
- **SC-002**: Tỷ lệ phân loại tự động chính xác các slide/khối nội dung rõ ràng vào đúng 7 mục đạt tối thiểu 85% trên bộ dữ liệu báo cáo QPN mẫu thực tế mà không cần di chuyển thủ công.
- **SC-003**: 100% thao tác chuyển tab giữa 7 mục đồng bộ hiển thị đúng phần tương ứng trên Preview trong dưới 0,3 giây.
- **SC-004**: Người dùng hoàn thành việc rà soát, bổ sung các mục còn thiếu và xuất file `.pptx` chuẩn hóa cho một báo cáo trong dưới 3 phút (giảm thời gian chỉnh sửa định dạng thủ công tối thiểu 60% so với làm tay trên PowerPoint).
- **SC-005**: 100% file `.pptx` xuất ra mở được bình thường trên phần mềm trình chiếu tiêu chuẩn với đầy đủ 7 mục đúng thứ tự, không mất ảnh QPN và không lỗi ký tự Việt/Hàn.

## Assumptions

- Định dạng đầu vào và đầu ra chính trong phạm vi phiên bản đầu là `.pptx` (PowerPoint OpenXML), khớp với toàn bộ 428 file trong bộ dữ liệu đối sách thực tế.
- Các mục 1, 2, 3, 4, 6, 7 mỗi mục ánh xạ về 1 slide chuẩn theo mẫu thống nhất; chỉ riêng mục `5. Nội dung cải tiến` cho phép linh hoạt 1 đến nhiều slide tùy số lượng hạng mục cải tiến.
- Hệ thống sử dụng một mẫu thiết kế slide chuẩn mặc định thống nhất cho báo cáo QPN đầu ra (bố cục rõ ràng cho tiêu đề, ảnh QPN, bảng biểu và chữ), chưa yêu cầu người dùng tự thiết kế template từ đầu trong phiên bản này.
- Dữ liệu làm việc được xử lý theo từng file đơn lẻ trong mỗi phiên làm việc (không hỗ trợ xử lý hàng loạt nhiều file cùng lúc trong v1); chưa yêu cầu quản lý tài khoản phân quyền phức tạp hoặc lưu trữ kho báo cáo lịch sử dài hạn ở phiên bản đầu.
