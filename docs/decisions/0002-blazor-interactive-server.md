# 0002: Blazor Web App with Interactive Server render mode

- Date: 2026-12-24
- Status: Accepted

## Context
The admin and library UI is Blazor. The render mode decides where UI logic runs, how auth applies, and how much server resource UI interaction uses.

## Options
1. Interactive Server. UI state lives on the server and updates over a SignalR connection. Simple for one LAN process, and no large client download.
2. Auto (Server first, then WebAssembly). More moving parts and a larger client download.
3. WebAssembly only. Client-side auth and API calls. More complexity for no clear gain here.

## Decision
Interactive Server for the admin and library UI. Static server-rendered pages where possible. Video playback uses the native HTML5 `<video>` element, served from minimal API endpoints, not from Blazor.

## Consequences
- Authentication uses the same cookie as the app. Stream URLs are authorised by the server, not by the UI.
- Each interactive user holds a SignalR circuit. Keep the number of circuits small, and monitor it.
- Media streaming does not depend on this choice.
