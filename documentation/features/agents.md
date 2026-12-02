# Coding-agent activity

The island shows what terminal coding agents are doing: working (compact live activity with the project and current step), needs input (orange alert), finished (green alert), and an Agents tab listing every session.

## How it connects

- The app listens on `127.0.0.1:47823` (loopback only) for `POST /event` and `POST /agent`. It uses a minimal socket-based receiver, because `HttpListener` would need a URL reservation for 127.0.0.1.
- Agents with `http` hooks post the event JSON directly (the setup shown in Settings uses this). Command hooks can pipe it into `curl -s -m 2 -X POST --data-binary @- http://127.0.0.1:47823/event`.
- `curl.exe` ships with Windows 10 1803+. When the app is not running the connection is refused at once, so the agent is not slowed down.
- Settings > Coding agents shows the full hooks block and a "Copy hook setup" button. Paste it into the hooks section of the agent's settings file.

## Events used

| `hook_event_name` | Shown as |
|---|---|
| `SessionStart` | Session appears, "Ready" |
| `UserPromptSubmit` | Working, "Thinking" |
| `PreToolUse` | Working, with the step (`tool_name` + `tool_input.file_path`): "Editing main.cs", "Running a command", "Searching" |
| `Notification` | Needs input, with `message`; orange alert for 6 s |
| `PermissionRequest`, `Elicitation` | Needs input ("Asks to use Bash", or the question); a held `PermissionRequest` gets Allow / Deny buttons, or the question's options for `AskUserQuestion` |
| `Stop` | Finished: green alert for 3 s plus a Windows notification; fades to Ready after 15 min |
| `StopFailure` | Finished with "Stopped with an error" |
| `SessionEnd` | Session removed |

Other fields: `session_id` (required) and `cwd` (project name = last folder). Sessions with no events for 3 hours are dropped.

Clicking a session brings the most likely terminal to the front: a window whose title mentions the project, otherwise a terminal window.

## Allow / Deny from the island

When the `PermissionRequest` hook URL carries `?hold=<seconds>`, the app keeps that request open instead of answering at once. The island shows "<project> · Asks to use Bash · hover to answer" and the Agents tab gets **Allow** and **Deny** buttons on that session.

- Allow replies `{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"}}}`; Deny replies the same with `"behavior":"deny"` and a message.
- Clicking the row instead (or the hold running out) replies `{}`, so the agent shows its own prompt in the terminal as usual.
- Any other event from the same session releases the hold, so answering in the terminal also clears the buttons.
- The reply format follows the hooks documentation: <https://code.claude.com/docs/en/hooks.md#permissionrequest-decision-control>. A 2xx response with an empty or `{}` body means no decision.
- While a request is held, the agent may wait for the hook before showing its terminal prompt. Clicking the row releases it at once.
- The hook's own `timeout` must be longer than the hold. The setup in Settings > Coding agents uses `?hold=110` with `"timeout": 120`. Without `hold` (for example the older `/agent?source=claude` hooks with a 3 s timeout) requests are answered at once and nothing changes.

```json
"PermissionRequest": [{ "hooks": [{ "type": "http", "url": "http://127.0.0.1:47823/event?hold=110", "timeout": 120 }] }]
```

## Answering questions from the island

When the agent asks a multiple-choice question (the `AskUserQuestion` tool) and its `PermissionRequest` is held as above, the Agents tab shows the question instead of the session list: the header, the question, and each option as a card with its description. The alert reads "<project> · <question> · hover to answer".

- Single-choice: clicking an option answers it and moves to the next question (the tool asks up to four).
- Multiple-choice: click options to tick them, then **Next**.
- **Terminal** releases the request with `{}` and brings the terminal forward, so the question is answered there.
- After the last answer the app replies `allow` with `updatedInput`: the original `tool_input` unchanged, plus `answers`, a map from each question's text to the chosen label (several labels joined with ", "). This is the format in the hooks reference: <https://code.claude.com/docs/en/hooks.md#askuserquestion> and [Tools that require user interaction](https://code.claude.com/docs/en/hooks.md#tools-that-require-user-interaction).
- The free-text "Other" answer of the terminal prompt is not offered in the island; use Terminal for that.
- MCP `Elicitation` forms are shown read-only (the message), answered in the terminal.

Code: `AgentAsk` (Core, parsing, progress and the reply), `IslandLayout.AskOption` / `AskButton` / `AskHitTest`, `IslandScene.DrawAsk`, `IslandWindow.AnswerAsk`.

Try it by hand while the app runs (the reply prints once you answer in the island):

```powershell
'{"session_id":"q","hook_event_name":"PermissionRequest","cwd":"C:\work\demo","tool_name":"AskUserQuestion","tool_input":{"questions":[{"question":"Which framework?","header":"Framework","options":[{"label":"React","description":"Component library"},{"label":"Vue","description":"Progressive framework"}],"multiSelect":false}]}}' |
  curl.exe -s -m 120 -X POST --data-binary "@-" "http://127.0.0.1:47823/event?hold=110"
```

## Testing by hand

```powershell
'{"session_id":"t","hook_event_name":"Notification","cwd":"C:\\work\\demo","message":"Needs permission"}' |
  curl.exe -s -X POST --data-binary "@-" http://127.0.0.1:47823/event
```

Set `ISLET_PIN_PANEL=Agents` before starting the app to open the Agents tab without hovering.
