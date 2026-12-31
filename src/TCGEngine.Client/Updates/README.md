# Updates of your own build

A build can name the place where it looks for a newer version of itself. Put `update-source.json` into this folder before building:

```json
{
  "latest": "https://github.com/<owner>/<repository>/releases/latest/download/update.json",
  "files": "https://github.com/<owner>/<repository>/releases/download/v{version}/",
  "page": "https://github.com/<owner>/<repository>/releases/latest",
  "keys": ["<the public key, base64>"]
}
```

- `latest` is a list of the newest version's packages with their sizes and SHA-256 sums. Beside it lies `update.json.sig`, its
  signature. The game believes nothing that is not signed by one of the `keys`.
- Make a key pair once and keep the private half outside the repository:
  `openssl ecparam -name prime256v1 -genkey -noout -out update.key`, then
  `openssl ec -in update.key -pubout -outform DER | base64 -w0` for `keys`. Sign with `openssl dgst -sha256 -sign update.key`.

Without the file the game asks nobody and shows nothing about updates.
