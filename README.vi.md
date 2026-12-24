# TangDock

Dock miễn phí cho Windows, xếp được **nhiều tầng icon** trong một cửa sổ.

[English](README.md)

![TangDock](docs/screenshot.png)

## Tính năng

- Nhiều tầng, kéo thả file, thư mục và lối tắt
- Sub-dock và nhiều dock riêng
- Tiện ích: Start, CPU, RAM, ổ đĩa, đồng hồ, thời tiết, tốc độ mạng, Thùng rác, âm lượng, pin, khay hệ thống ẩn
- Chấm báo ứng dụng đang chạy, chuyển cửa sổ, tầng riêng cho ứng dụng đang chạy
- Phóng to, nảy, gợn sóng nước, âm thanh khi bấm, 7 theme
- Tự ẩn, gọi bằng mép màn hình, phím tắt, chạy cùng Windows
- Tự sao lưu danh sách icon
- Giao diện tiếng Việt và tiếng Anh

## Cài đặt

Cần Windows 10 hoặc 11 (được viết và dùng trên Windows 11). Không phải cài thêm gì: app chạy trên .NET Framework có sẵn trong Windows.

1. Tải `TangDock.exe` ở mục [Releases](../../releases).
2. Đặt vào một thư mục riêng ghi được (đừng để trong `Program Files`). Thiết lập được lưu cạnh file exe.
3. Chạy file. File chưa được ký số nên Windows SmartScreen có thể cảnh báo: chọn **More info > Run anyway** nếu bạn tin tưởng, hoặc tự build.

## Cách dùng

- **Chuột phải** vào dock để thêm file, thư mục, tiện ích, sub-dock, tầng hoặc dock mới.
- Kéo icon để đổi chỗ. Kéo vào giữa sub-dock để cho icon vào trong.
- Mở **Cài đặt** từ menu đó. Chọn ngôn ngữ ở tab **Chung**.
- Gỡ: tắt **Chạy cùng Windows**, Thoát, rồi xóa thư mục.

Tiện ích khay hệ thống ẩn chỉ mở bảng icon ẩn của Windows, vì Windows không cho chương trình khác chứa icon khay của taskbar.

## Riêng tư

App chỉ ra mạng cho tiện ích thời tiết: sau khi bạn chọn thành phố, tên và tọa độ của nó được gửi tới [open-meteo.com](https://open-meteo.com).

## Build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Dùng trình biên dịch C# có sẵn trong Windows (chỉ cú pháp C# 5).

## Góp ý và đóng góp

- Gặp lỗi hoặc muốn thêm tính năng? Tạo một [Issue](https://github.com/tongocbaobao/TangDock-app/issues), ghi phiên bản Windows và các bước làm ra lỗi.
- Hỏi đáp và ý tưởng: vào [Discussions](https://github.com/tongocbaobao/TangDock-app/discussions).
- Muốn sửa mã: fork repo rồi gửi pull request. Chỉ dùng cú pháp C# 5, chữ trên giao diện viết dạng `L.T("tiếng Việt", "English")`, và kiểm tra `build.ps1` chạy được.

Đừng đính kèm `dock.json` khi chưa xem lại: file đó liệt kê file và thư mục riêng của bạn.

## Giấy phép

[MIT](LICENSE)
