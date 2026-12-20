# Development OTP

Run `./scripts/dev.sh`. The loopback Compose stack enables `DEVELOPMENT_AUTH_ENABLED`; the API additionally requires the ASP.NET Core Development environment. Use only a synthetic mobile number. No SMS is transmitted.

Open the Customer App, request a code, and copy the development challenge identifier displayed on the OTP screen. Run `./scripts/dev-otp.sh` and paste the identifier at its prompt. Enter the returned code in the browser. The command uses local Docker access, not an HTTP endpoint. Do not copy codes into logs, screenshots or issue reports.

Defaults are six digits, 120 seconds of validity, a 60-second cooldown and five attempts per challenge. Encrypted delivery data is inaccessible after expiry and cleared on consumption or replacement. Do not expose Docker access or the development key volume to untrusted users. A real, approved delivery provider and a retention job are production prerequisites.
