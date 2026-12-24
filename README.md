# Docsum

A personal document assistant for German bureaucratic letters.
Upload a PDF, get a plain-language summary, and ask questions about what you need to do next.

## Features

- **Authentication** — email + password with email confirmation and password reset, or "Continue with Google"; HttpOnly session cookie, rate-limited auth endpoints
- **Nested folders** — organise letters in a folder tree
- **PDF upload** — validated by magic bytes, 10 MB limit, stored under server-generated names
- **Background processing** — text extraction on upload, status transitions (`Uploaded → Processing → Done/Failed`)
- **Letter view** — read the original PDF next to its summary and chat, or open it in a new tab
- **AI summary** — short plain-language summary of each letter (optional, requires an API key)
- **Scanned letters** — local OCR (Tesseract), optionally refined page by page by an AI vision model
- **Document chat** — ask questions grounded in the letter text, and attach photos or PDFs of forms for help filling them in; conversation history is persisted
- **Move / delete** — move documents between folders, delete documents and folders safely

## Tech stack

- Frontend: React 19, TypeScript, React Router, TanStack Query, Vite
- Backend: ASP.NET Core (Clean Architecture), EF Core
- Database: PostgreSQL (Podman)
- PDF text extraction: PdfPig, with Tesseract OCR (via poppler's `pdftoppm`) for scanned letters
- AI: any OpenAI-compatible chat-completions endpoint

## Architecture

```text
Domain ← Application ← Infrastructure ← Server
```

| Project | Responsibility |
|---|---|
| `Docsum.Domain` | `User`, `Document`, `Folder`, `ChatMessage` |
| `Docsum.Application` | Services, DTOs, abstractions (no EF/HTTP) |
| `Docsum.Infrastructure` | EF Core, repositories, file storage, PdfPig, AI client, processing worker |
| `Docsum.Server` | ASP.NET Core controllers, cookie auth, DI composition |
| `Docsum.Application.UnitTests` | Unit tests of the use cases, with hand-written fakes |
| `Docsum.Infrastructure.UnitTests` | Unit tests of infrastructure classes (AI client, security), HTTP stubbed |
| `Docsum.IntegrationTests` | The real API against a throwaway PostgreSQL (Testcontainers) |
| `Docsum.Client` | React SPA |

## Running locally

1. Start the database:

   ```bash
   podman start docsum-postgres
   ```

2. Configure the connection string (once):

   ```bash
   dotnet user-secrets set "ConnectionStrings:Default" \
     "Host=localhost;Database=docsum;Username=docsum_admin;Password=..."
   ```

3. Apply migrations:

   ```bash
   dotnet ef database update --project Docsum.Infrastructure --startup-project Docsum.Server
   ```

4. Start the API:

   ```bash
   dotnet run --project Docsum.Server --launch-profile http
   ```

5. Start the client in another terminal:

   ```bash
   cd Docsum.Client
   bun install
   bun run dev
   ```

The client runs on `http://localhost:5173` and proxies `/api` to `http://localhost:5119`.

Uploaded files are written to `Docsum.Server/storage` by default. Override with
`Storage:Path` in configuration for deployments.

## AI configuration (optional)

Text extraction works without AI. Summaries and chat require an OpenAI-compatible
endpoint (OpenAI, Groq, Azure OpenAI, OpenRouter, Gemini's OpenAI-compatible API, …).
`appsettings.json` ships with Groq defaults, so only the key is required:

```bash
dotnet user-secrets set "Ai:ApiKey" "gsk_..." --project Docsum.Server
```

Or point it at another provider (these override `appsettings.json`):

```bash
dotnet user-secrets set "Ai:BaseUrl" "https://api.openai.com/v1" --project Docsum.Server
dotnet user-secrets set "Ai:Model"   "gpt-4o-mini"              --project Docsum.Server
dotnet user-secrets set "Ai:ApiKey"  "sk-..."                   --project Docsum.Server
```

Restart the API after changing these — options are bound at startup.

Other settings:

```jsonc
"Ai": {
  "BaseUrl": "https://api.groq.com/openai/v1",
  "Model": "openai/gpt-oss-120b",
  "ApiKey": "",          // keep out of appsettings.json; use user-secrets/env vars
  "TimeoutSeconds": 120
}
```

Groq's free tier is enough for development (~1,000 requests/day, 8K tokens/minute on
`openai/gpt-oss-120b`). Model names change: `GET /openai/v1/models` with your key lists
what is currently available.

Without a key the API still extracts text and marks documents `Done`; `summary`
stays `null` and chat returns `503`. Once a key is configured, open a document and use
**Generate summary** (or `POST /api/documents/{id}/summarize`) to summarize documents
that were processed earlier.

> **Privacy:** letters and files attached in the chat are sent to the configured provider when summaries or chat
> answers are generated. These are often sensitive tax/insurance documents. Use a
> provider with appropriate data-processing terms, or a self-hosted model.

## Sign-in and accounts

- **Passwords:** 15–64 characters, no composition rules (NIST SP 800-63B). Hashed with BCrypt;
  input over BCrypt's 72-byte limit is rejected rather than silently truncated.
- **Leaked passwords** are rejected at sign-up and password reset, using the free
  [Pwned Passwords](https://haveibeenpwned.com/Passwords) API. Neither the password nor its full hash
  leaves the server: only the first 5 of 40 characters of its SHA-1 hash are sent, the API returns every
  known hash with that beginning, and the server looks for a match itself. If the API doesn't answer
  within 3 seconds, the request continues without the check and a warning is logged.
- **Email confirmation:** new password accounts must open a signed link (24 h, single use) before
  signing in. Registering an address that already has an account gives the same answer and emails
  the owner instead, so the form can't be used to discover who has an account.
- **Password reset:** "Forgot password?" emails a signed link (1 h, works until the password changes).
  The answer is the same whether or not the address has an account. The link also confirms the address,
  and lets someone who signed up with Google add a password. The owner gets an email after every change.
- **Sessions:** the cookie is checked against the account on every request, so a new password signs out
  all other devices at once.
- **Rate limit:** 10 auth requests per minute per IP (`429` after that).
- **Emails:** sent over SMTP by a background worker with retries, so sign-up never waits for the mail
  server. Until `Smtp:UserName` and `Smtp:Password` are set, emails are written to the API log instead
  (`EMAIL (not sent, dev mode)`). Queued emails are lost on a restart; users can request a new link.
- **Links in emails** point at `Auth:PublicBaseUrl` (default `http://localhost:5173`).

To send real emails with Gmail (up to about 500 a day), turn on 2-Step Verification for the account,
create an app password at <https://myaccount.google.com/apppasswords>, and enter it without spaces:

```bash
dotnet user-secrets set "Smtp:UserName" "your.docsum.account@gmail.com" --project Docsum.Server
dotnet user-secrets set "Smtp:Password" "abcdefghijklmnop"              --project Docsum.Server
```

For another provider, also set `Smtp:Host`, `Smtp:Port` and `Smtp:FromAddress`.
Port 465 needs `Smtp:Security` = `SslOnConnect`.

### Continue with Google (optional)

The button only appears once credentials are configured.

1. In the [Google Cloud Console](https://console.cloud.google.com/apis/credentials), create an
   **OAuth client ID** of type *Web application*.
2. Add the authorised redirect URI `http://localhost:5173/api/auth/external/google/signin`
   (it goes through the Vite proxy, so cookies land on the app's origin).
3. Store the credentials as user secrets:

```bash
dotnet user-secrets set "Authentication:Google:ClientId"     "....apps.googleusercontent.com" --project Docsum.Server
dotnet user-secrets set "Authentication:Google:ClientSecret" "GOCSPX-..."                     --project Docsum.Server
```

Users are matched by Google's account id, not by email. A Google sign-in links to an existing
account only when Google reports the email as verified; if that account was never confirmed, its
password is removed (whoever registered it never proved they own the address).

## Processing pipeline

A hosted worker polls every 3 seconds for new uploads:

1. `Uploaded` → `Processing`
2. Extract text with PdfPig → `ExtractedText`
3. If the PDF is a scan (fewer than 25 visible characters per page), render the pages at 300 dpi
   and run Tesseract OCR → `ExtractedText`, `TextSource = Ocr`
4. If AI is configured, generate a summary → `Summary`
5. `Done`, or `Failed` with an `ErrorMessage` (unreadable PDF, OCR not installed, no text found)

Documents interrupted by a shutdown are re-queued on startup. Failed documents can be retried
from the document page or with `POST /api/documents/{id}/reprocess`.

### OCR for scanned letters

Scans need Tesseract with German language data, plus poppler-utils to render pages:

```bash
sudo dnf install tesseract tesseract-langpack-deu poppler-utils          # Fedora
sudo apt install tesseract-ocr tesseract-ocr-deu poppler-utils           # Debian/Ubuntu
```

The API logs `OCR available` or the reason it is not on first use. Without OCR, text PDFs still
work and scans fail with a clear message. OCR itself runs locally.

```jsonc
"Ocr": {
  "Enabled": true,
  "Languages": "deu+eng",  // Tesseract codes joined with '+'
  "Dpi": 300,
  "MaxPages": 20
  // optional: "TesseractPath", "PdftoppmPath", "PageTimeoutSeconds" (default 120)
}
```

### Reading scans with an AI vision model

Scans are read in two steps. First Tesseract reads them in seconds, so the text, summary and chat
are usable right away. Then a separate background worker (`VisionUpgradeWorker`) lets the vision
model re-read the scan and replaces the text and summary; the document page shows "Improving the
text with AI…" meanwhile and refreshes itself. New uploads never wait behind it. Only when
Tesseract finds nothing does the vision model read the scan immediately.

The vision model reads **page by page, with Tesseract's text for the same page as a hint**. The two fail in opposite ways: Tesseract spells names right but
garbles digits, layout and checkboxes; vision models get layout, numbers and checkboxes (`[x]` /
`[ ]`) right but sometimes "autocorrect" names or invent plausible text. The model is told to take
spelling hints from the OCR text but read every digit from the image.

Fallbacks: a page the model could not finish (output limit) keeps its OCR text; if the model fails
entirely (rate limit, wrong key, model removed), the whole document uses OCR text and the API logs
a warning. Runaway repetition, which vision models produce on machine-readable code strips, is cut off.

```jsonc
"Vision": {
  "Enabled": true,
  "Model": "qwen/qwen3.8-27b",   // Groq; BaseUrl and ApiKey default to the Ai section
  "Dpi": 150,
  "MaxPages": 10,               // later pages keep their OCR text
  "MaxOutputTokens": 1000       // per page; Groq's free plan allows 1,000 output tokens per minute
  // optional: "BaseUrl", "ApiKey" (another provider), "MaxRateLimitWaitSeconds" (90), "TimeoutSeconds" (120)
}
```

> **Free plan speed:** with Groq's free plan the reader waits out the per-minute limit between
> pages, so improving a 4-page letter takes about 3–4 minutes (the quick OCR version is there meanwhile).
>
> **Privacy:** page images (including signatures and handwriting) are sent to the vision provider.
> Set `"Vision": { "Enabled": false }` to keep scans local; Tesseract alone is then used.
>
> `qwen/qwen3.8-27b` is a **preview** model on Groq and may be withdrawn at short notice; the OCR
> fallback keeps scans working if that happens.

## API

All document/folder/chat routes require the `auth_token` cookie.

### Auth

| Method | Route | Description |
|---|---|---|
| `POST` | `/api/auth/register` | `{ email, password }` → `202`, sends confirmation email |
| `POST` | `/api/auth/verify-email` | `{ token }`, sets cookie (`409` if already confirmed) |
| `POST` | `/api/auth/resend-verification` | `{ email }` → always `202` |
| `POST` | `/api/auth/forgot-password` | `{ email }` → always `202`, sends a reset link if the account exists |
| `POST` | `/api/auth/reset-password` | `{ token, password }`, sets cookie, signs out other devices (`410` for a bad link) |
| `POST` | `/api/auth/login` | `{ email, password }`, sets cookie (`403` until email is confirmed) |
| `GET` | `/api/auth/providers` | `{ google }`: which external sign-ins are configured |
| `GET` | `/api/auth/external/google` | browser navigation: starts Google sign-in |
| `POST` | `/api/auth/logout` | clears cookie |
| `GET` | `/api/auth/me` | current user |

### Folders

| Method | Route | Description |
|---|---|---|
| `GET` | `/api/folders` | flat list `[{ id, name, parentId }]` |
| `POST` | `/api/folders` | `{ name, parentId? }` |
| `PUT` | `/api/folders/{id}` | `{ name, parentId? }` (rename/move) |
| `DELETE` | `/api/folders/{id}` | contents move one level up, then folder is removed |

### Documents

| Method | Route | Description |
|---|---|---|
| `GET` | `/api/documents` | list documents |
| `GET` | `/api/documents/{id}` | detail incl. `summary`, `errorMessage`, `folderId` |
| `GET` | `/api/documents/{id}/file` | the original PDF, shown inline in the browser |
| `POST` | `/api/documents` | multipart: `file`, optional `folderId` |
| `PATCH` | `/api/documents/{id}` | `{ folderId }` — move (`null` = root) |
| `POST` | `/api/documents/{id}/summarize` | regenerate the summary with the configured AI |
| `POST` | `/api/documents/{id}/reprocess` | run text extraction/OCR and summary again |
| `DELETE` | `/api/documents/{id}` | removes DB row, stored file and chat attachments |

### Chat

| Method | Route | Description |
|---|---|---|
| `GET` | `/api/documents/{id}/chat` | full conversation history |
| `POST` | `/api/documents/{id}/chat` | multipart: `question`, optional `files` (up to 3) → `{ user, assistant }` |
| `GET` | `/api/documents/{id}/chat/attachments/{attachmentId}` | an attached file, shown inline |

**Chat attachments:** photos (JPG, PNG, WebP; up to 3 MB, and the page shrinks them
first, which also removes location data) and PDFs (up to 10 MB), e.g. a form you need
help with. Each file is turned into text once and kept with the conversation, so later questions still
know it. Photos are read by the vision model with Tesseract as a hint and fallback; PDFs use their text
layer, or Tesseract for scans. Photos share the vision model's rate limit with scan processing, so on
Groq's free plan they can take a minute or two. If the chat model's own per-minute limit is used up, the
answer waits for up to a minute instead of failing.

### Example

```bash
curl -c cookies.txt -X POST http://localhost:5119/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"you@example.com","password":"..."}'

curl -b cookies.txt -F "file=@letter.pdf;type=application/pdf" \
  http://localhost:5119/api/documents

curl -b cookies.txt -F "question=What goes in each field?" -F "files=@form.jpg" \
  http://localhost:5119/api/documents/1/chat
```

## Tests

```bash
dotnet test
```

| Project | Kind | What it checks | Needs |
|---|---|---|---|
| `Docsum.Application.UnitTests` | unit | Business rules: auth, upload/view/move/delete/summarize, folders, chat, scan processing | nothing |
| `Docsum.Infrastructure.UnitTests` | unit | AI client payloads and retries, transcript cleanup, password hashing, leaked-password check, email tokens, SMTP sending and retries | nothing |
| `Docsum.IntegrationTests` | integration | Migrations, sign-up/sign-in with real cookies and rate limiting, users can't reach each other's documents, chat attachments, upload → background processing, the vision upgrade's safe save | Docker or Podman |

The integration tests start the real API in memory (`WebApplicationFactory`) and a PostgreSQL
container (Testcontainers), with a fresh database per test. Only the outside world is faked:
email, AI, OCR and the leaked-password API. With rootless Podman, start its Docker-compatible socket first:

```bash
systemctl --user start podman.socket     # or "enable --now" to keep it on after reboots
```

To run only the fast tests: `dotnet test --filter "FullyQualifiedName!~IntegrationTests"`.
