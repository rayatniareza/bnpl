# Development administrator

After startup run `./scripts/create-dev-admin.sh ry.owner` in a local terminal. Enter a unique temporary password at the hidden prompt (12+ characters, upper and lower case, digit and symbol). The command accepts stdin, not a password argument. It does not reset an existing user. Sign in at http://localhost:5176 and change the temporary password before opening any administrative pages.

Do not use production credentials or enable this workflow outside loopback development. There is no public admin registration. Administrative MFA, approved account recovery and operator provisioning are production prerequisites.
