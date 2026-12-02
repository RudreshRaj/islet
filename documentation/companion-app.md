# Phone companion app: what it can do and what it needs

> Deferred: not being built now. This page keeps the options for when it is picked up.

A separate Android app (Expo / React Native, installed through Dropdock) that pairs with Islet on the PC. Nothing is built yet; this lists the options so we can pick a first version.

## What can be built

### PC → phone (see and control the PC from the phone)
1. **Now playing remote**: artwork, title, progress, play / pause / next / seek, volume, synced lyrics on the phone.
2. **Coding-agent alerts**: a push notification when an agent needs input or finishes (from the M8 hook events), the live list of sessions per project, and replying "yes / no / text" to send keystrokes back to that terminal.
3. **Live system dashboard**: CPU, GPU, RAM, network and game FPS on the phone as a second screen while gaming (from the M7 Stats data).
4. **Quick controls**: lock, sleep, mute mic (meetings), volume, brightness, power mode, Wi-Fi / Bluetooth, open an app, show desktop.
5. **Presentation and touchpad remote**: next / previous slide, a touchpad and keyboard for a couch PC.
6. **Focus timer sync**: start, pause and see the Pomodoro from either device; the phone buzzes when a session ends.
7. **Wake on LAN**: wake the PC from the phone when both are on the same network.

### Phone → PC (the phone shows up in the island)
8. **Phone notifications in the island**: Android's notification listener forwards messages, calls and app alerts; tap one on the PC to open it on the phone.
9. **Call panel**: incoming call with caller name in the island; answer / decline (decline, plus mute PC media, are reliable; answering needs the phone's call APIs).
10. **Phone battery** in the island and the Quick Settings Devices list, with a low-battery alert.
11. **Clipboard sync** both ways (text, links, images), landing in the clipboard history.
12. **File drop**: send photos and files from the phone to the island's shelf, and shelf files to the phone.
13. **Find my phone**: ring it from the island.

### Optional extras
14. **Build and deploy activity**: Dropdock uploads or CI runs as a live activity on both screens.
15. **Stream chat**: Twitch / YouTube live chat in the island for streaming, readable on the phone too (the "live chat" part of the roadmap).

## What it needs

| Piece | What | Notes |
|---|---|---|
| Phone app | Expo (React Native) Android app, with a few native modules: notification listener, foreground service, file picker, Wake on LAN | Shipped and updated through Dropdock |
| Connection | WebSocket server in Islet on the local network (one port) | Windows Firewall needs one inbound rule: one admin prompt, like the certificate |
| Pairing | Settings shows a QR code (PC address, port, one-time code); the phone scans it and both keep a shared key | Each message is signed with the key; paired phones can be removed from Settings |
| Finding the PC | mDNS / DNS-SD (`_islet._tcp`) so a changed IP address still works | Same Wi-Fi only in the first version |
| Away from home (later) | A relay (for example a Cloudflare Worker, as Dropdock uses) or Tailscale | Optional; the first version stays local-only |
| Push when the app is closed | Foreground service on the local network; push through FCM only if we add the relay | |
| Android permissions | Notification access (for 8, 9), phone state (9), nearby devices / local network, battery-optimisation exemption for the background service | Asked when each feature is turned on |
| PC side | New `CompanionService` (WebSocket + pairing), a "Phone" section in Settings, plus phone items in the island (notifications, calls, battery) | Reuses the existing media, agents, stats, clipboard and shelf models |

## Suggested first version

- Pairing by QR code.
- Now playing remote (1).
- Coding-agent alerts with reply (2).
- Quick controls (4).
- Phone notifications and battery in the island (8, 10).
- Clipboard sync (11).

These need no relay, use only common permissions, and cover the most-used moments: the agent waiting for you, music, and the phone buzzing while you are at the PC.
