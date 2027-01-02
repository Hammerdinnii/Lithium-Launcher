# Sign-up API

The launcher makes a new LithiumRR account with one request. The server decides whether it is accepted.

## `POST /launcher/register`

| Part | Value |
| --- | --- |
| Address | The server address from the launcher, always HTTPS |
| Header | `X-Lithium-Client: launcher` |
| Header | `Content-Type: application/json` |

```json
{ "username": "PlayerOne", "password": "a few words in a row" }
```

The launcher checks these rules before it sends anything:

| Field | Rule |
| --- | --- |
| `username` | 3 to 20 letters, numbers, `_`, or `-`. It starts with a letter or number and has at least one letter |
| `password` | 8 to 128 characters, not only spaces, and not the same as the username |

## Answers

| Status | What the launcher does |
| --- | --- |
| `201` or `200` | Empties the password fields and offers the recovery codes, hidden at first |
| `400` | Shows the reason, at the username or password if `field` names one |
| `409` | Shows that the username is taken |
| `429` | Shows the reason and counts down |
| `503` | Shows the reason, for example that sign-ups are paused |
| `404`, `405`, `501`, or a redirect | Offers the server's `/register` page in the browser |
| Any other `5xx`, or no answer | Says that the account may exist, and offers the sign-in page |

A new account:

```json
{ "username": "PlayerOne", "recoveryCodes": ["XXXXX-XXXXX-XXXXX-XXXXX"] }
```

The real answer has eight codes. The launcher accepts 1 to 32 codes with letters, numbers, and `-`.

A refusal:

```json
{ "error": "That username is reserved. Pick another one.", "field": "username" }
```

| Field | Meaning |
| --- | --- |
| `message`, `error_description`, or `error` | A sentence for the player, up to 300 characters. Single words such as `not_found` are treated as codes and not shown |
| `field` | `username`, `password`, or anything else |
| `retryAfterSeconds` | How long to wait. The `Retry-After` header wins when both are there. The longest wait is one day |

The launcher never follows a redirect with a password, and never logs the password or the codes.
