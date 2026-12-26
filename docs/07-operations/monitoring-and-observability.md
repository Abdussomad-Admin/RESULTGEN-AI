# Monitoring

| Question | Where to look today |
|---|---|
| Is it running? | `GET /api/health`. Render calls it and restarts the app if it stops answering |
| What went wrong? | The app's log in Render. Unknown errors are logged in full there; the browser gets a general message |
| Is the AI working? | The table of AI executions: agent, prompt version, model, tokens, time, status and error for every call |
| Who changed what? | The Activity log page: person, action, time. Never the marks themselves |

Prompts, replies, passwords, keys and student names are not written to the log on purpose.

**Still thin:** no alerts, no dashboards, no tracing and no error-tracking service. For real schools, start with an outside check of
`/api/health`, an alert on errors, and an alert when most AI calls fail.
