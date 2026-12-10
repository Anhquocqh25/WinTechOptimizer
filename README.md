# WinTech Optimizer v2.2.0

Phần mềm **Portable** (chạy ngay không cần cài đặt) dành cho kỹ thuật viên cài Win & tối ưu máy tính Windows 10/11.

## Cấu trúc thư mục trên USB
Copy file `WinTechOptimizer.exe` từ thư mục `publish\` cùng với `Apps\` và `Drivers\` lên USB:
```text
USB:\WinTechOptimizer\
├── WinTechOptimizer.exe   (File chạy duy nhất, tự yêu cầu quyền Admin)
├── Apps\                  (Bỏ file .exe / .msi cài đặt offline vào đây)
│   └── apps_manifest.json (Khai báo silent switch hoặc chế độ interactive cho từng file)
├── Drivers\               (Bỏ các thư mục driver .inf hoặc bộ cài .exe vào đây)
│   └── Network\           (Driver LAN/Wi-Fi offline ưu tiên nạp trước)
├── Presets\               (Lưu các preset tùy chỉnh do kỹ thuật viên tạo)
└── Backups\               (Tự động tạo khi tối ưu để lưu snapshot 5 domain & hoàn tác chính xác)
```

## Định dạng `Apps\apps_manifest.json`
Hỗ trợ tra cứu không phân biệt hoa/thường theo đường dẫn tương đối trong `Apps/` hoặc `Drivers/`, sau đó theo tên file. Có thể khai báo dạng chuỗi hoặc object:
```json
{
  "7z-x64.exe": "/S",
  "EVKey.exe": { "silentArgs": "/VERYSILENT /NORESTART", "interactive": false },
  "OfficeSetup.exe": { "silentArgs": "/configure configuration.xml", "interactive": false }
}
```
- File `.exe` không có trong manifest sẽ tự động mở giao diện cài đặt tương tác (interactive) thay vì ép `/S`, và được bỏ qua an toàn khi chạy CLI `--apply`.
- Thư mục làm việc (`WorkingDirectory`) luôn được đặt về thư mục chứa file cài đặt để hỗ trợ cấu hình tương đối (như `configuration.xml`).

## Chế độ dòng lệnh tự động (CLI Silent Mode)
Có thể xuất file cấu hình `.json` từ giao diện (`Export JSON`), sau đó chạy tự động không cần bấm tay:
```bat
WinTechOptimizer.exe --apply profile.json
```

## Điểm nổi bật trong v2.2.0
- Xác nhận an toàn Auto-Setup & Disk Cleanup (`Windows.old` và `DISM /ResetBase` mặc định không chọn, yêu cầu xem trước phạm vi & xác nhận rõ ràng).
- Kiểm tra mã thoát (`0`, `3010`, lỗi) và xác minh trạng thái sau khi chạy; các tác vụ nặng (`SFC`, `DISM`, `CompactOS`, `pnputil`) không bị ngắt timeout giữa chừng và hiển thị trạng thái `"Đang chạy lâu..."`.
- Hỗ trợ ổ hệ điều hành động (không phụ thuộc ổ `C:`), an toàn đa hệ điều hành (multi-boot).
- Sao lưu & hoàn tác chính xác 5 domain (Registry từng khóa/giá trị, Services, Scheduled Tasks, DNS theo từng card mạng, Power).
