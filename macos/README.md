# macOS 构建说明

需要 macOS 13+ 与 Xcode Command Line Tools。

```bash
chmod +x build.sh
./build.sh
```

产物：

- `MimuMonService/.build/release/MimuMonService`
- `MimuMonSettings/.build/release/MimuMonSettings`

运行 Settings，选择 Service 路径后安装 LaunchAgent。
