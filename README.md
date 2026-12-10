# WinTech Optimizer v1.0

Phần mềm **Portable** (chạy ngay không cần cài đặt) dành cho kỹ thuật viên cài Win & tối ưu máy tính Windows 10/11.

## Cấu trúc thư mục trên USB
Copy file `WinTechOptimizer.exe` từ thư mục `publish\` cùng với `Apps\` và `Drivers\` lên USB:
```
USB:\WinTechOptimizer\
├── WinTechOptimizer.exe   (File chạy duy nhất, tự yêu cầu quyền Admin)
├── Apps\                  (Bỏ file .exe / .msi cài đặt offline vào đây)
│   └── apps_manifest.json (Tùy chọn: khai báo silent switch riêng cho từng file)
├── Drivers\               (Bỏ các thư mục driver .inf hoặc bộ cài .exe vào đây)
└── Backups\               (Tự động tạo khi chạy tối ưu để lưu Registry backup)
```

## Chế độ dòng lệnh tự động (CLI Silent Mode)
Có thể xuất file cấu hình `.json` từ giao diện (`Export JSON`), sau đó chạy tự động không cần bấm tay:
```bat
WinTechOptimizer.exe --apply profile.json
```
