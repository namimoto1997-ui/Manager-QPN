# Quản lý quy tắc chuẩn hóa đối sách

Mở ChuanHoaDoiSach.exe trong thư mục bản mapping. Sửa **data/quy-tac.json** cạnh file exe bằng trình soạn thảo UTF-8 rồi mở lại app. Các bản JSON tách riêng từng mục trong mảng `muc`. Số mục là mã cố định, không phải số slide. Một mục có thể chứa nhiều slide.

| Mã | Phần báo cáo | Cấu hình riêng và các trường liên quan trong JSON |
|---|---|---|
| 1 | Bìa, luôn là slide đầu | `chuanHoaBia` bật sửa bìa, `biaDong1`, `biaDong2`, `coChu.bia`, `coChu.biaDam`. Khi tắt, vẫn đọc thông tin để đặt tên file. |
| 2 | 1. Hiện trạng | `tachHienTrangNguyenNhan` cho phép tách khi nhận ra bố cục gộp. `promptQpn` dùng khi đọc ảnh phiếu bằng AI. |
| 3 | 2. Nguyên nhân | `dauMucNguyenNhan` đặt từ khóa và tiêu đề nhóm sản xuất, lọt lỗi. Số lỗi dùng để bổ sung slide mục 5. |
| 4 | 3. Xử lí tạm thời | `coChuThanBai`, `gianDong` cho danh sách hành động. |
| 5 | 4. Đối sách cải tiến | `dongCaiTien`, `mau`, `coChu.nhanTruocSau` cho tiêu đề lỗi, Trước/Sau và mũi tên. |
| 6 | 5. Đối sách kiểm soát | `chiGiuKiemSoatCuoi` chuyển các slide kiểm soát trước slide kiểm soát cuối sang mục 5. Đặt false để giữ nhiều slide kiểm soát. |
| 7 | 6. Hiệu quả cải tiến | `tuKhoa` có ưu tiên cao nhất để phân biệt với mục 5. `tuKhoaPhu` xét cuối cùng. |
| Xuất file | Tên gợi ý | `tenFile`, `maMqisMacDinh`, `boTienToSM`, `lamSachTenLoi`, `fileDuLieu.bangModelItem`. |

## Ví dụ chỉnh mục 4

Tìm dòng có mã 4 trong mảng `muc`. Giữ các trường còn lại. Đổi `tuKhoa` thành `["TẠM THỜI", "BIỆN PHÁP KHẨN"]`, `coChuTieuDe` thành 18 và `coChuThanBai` thành 14. Đặt `uuTienTuKhoa` ở cấp ngoài cùng thành true để AI chỉ phân loại slide chưa nhận diện được. Chọn tay luôn được ưu tiên. Mặc định false giữ cách ưu tiên AI của bản cũ khi bật AI.

- `tab` đổi tên trên giao diện. `tieuDe` và `nhanOval` đổi chữ xuất ra. Khi đổi tên, thêm cụm từ mới vào `tuKhoa` để nhận diện lại khi xử lý lần sau. Từ khóa có dấu, không phân biệt hoa thường. Danh sách mới thay toàn bộ danh sách cũ của mục.
- Cỡ 0 kế thừa từ `coChu`. Cỡ riêng từ 1 đến 400 pt. `thuNhoKhiBiDe` có thể làm cỡ thực tế nhỏ hơn. `font`, `kyTuKyHieu`, `fileDuLieu.chinhTa` áp dụng chung.
- `taoSlideCho` bằng false bỏ tạo slide thiếu của mục đó, vẫn giữ các slide đã có. Các mục được xếp theo mã tăng dần. Tạo slide chờ cần có bố cục nguồn.
- Khi cấu hình lỗi, xem cảnh báo trong Xem kết quả. App dùng mặc định cho lần mở đó. Nếu thư mục cạnh exe không ghi được, kiểm tra %APPDATA%\ChuanHoaDoiSach.
- File JSON bản cũ vẫn dùng được. Trường mới bị thiếu lấy giá trị mặc định. Giữ bản sao tùy chỉnh trước khi thay file. Bản chạy riêng chưa mang theo thiết lập AI và từ điển cá nhân của app cũ.

## Phạm vi

App Windows và các lệnh CLI `--ch`, `--chbatch` dùng ChuanHoa. Thêm `--rules "data/quy-tac.json"` cuối lệnh CLI để nạp file. Add-in và MCP dùng Normalizer riêng. Các thuật toán nhận diện hình, dàn trang và xử lý nội dung vẫn nằm trong ChuanHoa.cs.
