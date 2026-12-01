# Connectivity Gadget

A Windows 11 desktop gadget for monitoring network connectivity, along with an interactive web-based project viewer that showcases the full C#/WPF source code.

This repository contains two parts:

1. **Web Viewer (root)** — A React + TypeScript + Vite single-page app that presents the Connectivity Gadget project: feature overview, README, a browsable file tree, and syntax-highlighted source code with one-click copy.
2. **C# WPF Application (`public/csharp-project/`)** — The actual Connectivity Gadget: a transparent, always-on-top desktop gadget that pings configured targets and displays latency and packet-loss status.

## Features

### Desktop Gadget (C# / WPF)
- Transparent, always-on-top overlay hidden from the taskbar and Alt+Tab
- Color-coded LED status based on latency to each ping target
- Rolling 10-second packet loss percentage
- Immune to Win+D (Show Desktop)
- Position and settings persisted to `%APPDATA%\ConnectivityGadget\settings.json`
- Default targets: `8.8.8.8` (Google DNS) and `1.1.1.1` (Cloudflare DNS)

### Web Project Viewer
- Feature cards summarizing the gadget's capabilities
- Toggleable README view
- File tree navigation across all project source files
- Syntax highlighting (C#, XAML/XML, Markdown) with line numbers and copy-to-clipboard

## Tech Stack

| Layer | Technologies |
| --- | --- |
| Web Viewer | React 18, TypeScript, Vite 6, Tailwind CSS 4, react-syntax-highlighter |
| Desktop App | C#, .NET 8, WPF, System.Text.Json |

## Getting Started (Web Viewer)

Requires Node.js 18+.

```bash
npm install
npm run dev        # start dev server at http://localhost:3000
npm run build      # production build to dist/
npm run typecheck  # TypeScript type checking (tsc --noEmit)
```

## Building the Desktop Application

Requires Windows 10/11 and the .NET 8.0 SDK.

```bash
cd public/csharp-project
dotnet build -c Release
dotnet run
```

See [`public/csharp-project/README.md`](public/csharp-project/README.md) for details.

## Project Structure

```
.
├── index.html                  # Web viewer entry HTML
├── package.json                # Web viewer dependencies & scripts
├── vite.config.js              # Vite config (React + Tailwind, port 3000)
├── tsconfig.json               # TypeScript configuration
├── src/
│   ├── main.tsx                # React bootstrap
│   ├── App.tsx                 # Viewer UI: header, features, file tree, code viewer
│   ├── index.css               # Global styles (Tailwind)
│   └── data/projectFiles.ts    # Embedded source files shown in the viewer
└── public/
    └── csharp-project/         # The C# WPF Connectivity Gadget application
        ├── ConnectivityGadget.csproj
        ├── App.xaml / App.xaml.cs
        ├── MainWindow.xaml / MainWindow.xaml.cs
        ├── SettingsWindow.xaml / SettingsWindow.xaml.cs
        ├── Models/PingTargetViewModel.cs
        ├── Services/PingService.cs
        ├── Services/SettingsService.cs
        └── Styles/GadgetStyles.xaml
```

## License

No license has been specified yet. All rights reserved by the author.
