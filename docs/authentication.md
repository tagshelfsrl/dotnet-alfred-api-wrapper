# Authentication and errors

Use one `Alfred` per credential and environment. Reuse it for multiple requests, and dispose it when finished. `EnvironmentType.Production` is the default; specify `EnvironmentType.Staging` to test against staging with a staging credential.

| Environment | REST | Socket.IO |
| --- | --- | --- |
| Production | `https://app.tagshelf.com` | `https://sockets.tagshelf.io` |
| Staging | `https://staging.tagshelf.com` | `https://sockets.tagshelf.dev` |

| Credential | Factory | What goes on the wire |
| --- | --- | --- |
| API key | `CreateWithApiKeyAsync(apiKey, environment)` | `X-TagshelfAPI-Key` |
| API key from process environment | `CreateWithApiKeyFromEnvironmentAsync(environment)` | Same header; reads `ALFRED_API_KEY` |
| Username and password | `CreateWithOAuthAsync(username, password, environment)` | Exchanges form data at `/token`, then sends the bearer token |
| OAuth with two-factor authentication | `CreateWithOAuthAsync(username, password, otp, environment)` | Includes the one-time code in the token exchange |
| HMAC credential pair | `CreateWithHmacAsync(secretKey, apiKey, environment)` | Signs each request, including its final URI and exact body bytes, with `Authorization: amx …` |

For HMAC, use the identifier as `secretKey` and the Base64 signing key as `apiKey` (the factory's historical parameter names). Do not decode the signing key yourself. The socket service accepts an API key, not a bearer token or an HMAC signature. Do not log credentials, signed headers, or socket query strings.

For HMAC file uploads, supply a seekable stream when possible: the SDK hashes it and then rereads it for transmission. For a non-seekable stream it signs and replays the exact multipart bytes using a temporary file, not a file-sized memory buffer. Allow temporary disk space for the full request in this case.

For JSON API calls, catch `ApiException` from `TagShelf.Alfred.ApiWrapper.Core`. Inspect `StatusCode`, `ErrorMessage`, and `RetryAfter`. A transport failure has no HTTP status; its `InnerException` contains the underlying network error. `ResponseContent` is the raw error body and may contain tenant data. Streaming endpoints (`DownloadAsync` and Explore) use `HttpRequestException` for non-success HTTP responses.

The SDK does not automatically replay failed mutations. On HTTP 429, honor `RetryAfter.Delta` or `RetryAfter.Date` when provided. If submitting a job times out, check whether it exists before resubmitting. A correlation ID is a searchable caller reference, **not** an idempotency key.
