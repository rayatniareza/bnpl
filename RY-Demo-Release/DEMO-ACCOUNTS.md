# Demo accounts and synthetic data

There are no shared passwords, no real people, and no accounts preloaded in this release. The migrated database contains reference configuration, not the walkthrough's business records. Use unique operator passwords, separate browser profiles, and synthetic names, numbers, documents and bank details. Keep private account notes outside this package. The development OTP is retrieved by a Docker administrator, not delivered via SMS.

## Provision in order

1. Bootstrap one Backoffice operator using the existing API command. Run this from the release directory after migration. At the `read` step, enter a unique temporary password and press Enter; input is hidden. Do not pass a password as a command argument. The command does not reset an existing operator's password.

   ```console
   read -rs RY_ADMIN_PASSWORD
   printf '%s\n' "$RY_ADMIN_PASSWORD" | docker compose -p ry-demo --env-file .env exec -T api dotnet RY.Api.dll --create-dev-admin demo-owner
   unset RY_ADMIN_PASSWORD
   ```

2. Sign in at the Backoffice hostname and change the temporary password when prompted. Create a different operator with `TreasuryApprover` and `SettlementApprover` for maker-checker approval. Sign in to that account in a separate browser profile and rotate its temporary password. Never use the maker to approve their own transfer or batch.
3. Sign up at the Customer hostname with an owner-supplied synthetic mobile that matches the UI's expected format. Read `challengeId` from the OTP-request response in browser DevTools. Replace `CHALLENGE_ID` below with the actual UUID, then enter the returned code in the browser. Repeat for Gateway when it requests its own OTP. Do not share OTPs or record them in screenshots.

   ```console
   docker compose -p ry-demo --env-file .env exec -T api dotnet RY.Api.dll --dev-otp CHALLENGE_ID
   ```

4. Complete the synthetic Customer profile and submit KYC with generated placeholder images, not scans of actual documents. In Backoffice assign the KYC review, accept the required documents and approve the customer. In Customer, request the Individual Pay-in-Four offer. In Backoffice review, approve and activate a `200000000` IRR facility through the existing application workflow.
5. In Backoffice create and activate a synthetic merchant category and onboard a synthetic merchant. Complete its application and required document review, approve the agreement, and activate its main branch and terminal. Register and approve a checksum-valid **synthetic** primary bank account; never use real account details. Approve and activate the merchant. Provide its `MerchantOwner` with a unique temporary password and change it at first Merchant login. The Gateway does not have a separate account: it uses the synthetic Customer via the merchant's checkout link.
6. Make sure the current Tehran business date belongs to an open financial period. Create synthetic Treasury sources effective for that date (internal capital `50000000` IRR and simulated external-bank funding `70000000` IRR). Create the corresponding transfers, approve them as the separate Treasury approver, and wait for both to complete. When using a new date, review the period and funding validity again. Do not manufacture balances, change posted entries, or seed with SQL.

## Walkthrough and Ledger checks

1. In Merchant, create a unique order for `120000000` IRR using the active branch and terminal. Open its generated HTTPS link on the Gateway hostname. Sign in with Customer OTP, choose the facility, accept the terms and reserve credit. Expect `30000000` IRR initial payment, `90000000` IRR financed and `110000000` IRR remaining credit after reservation. Use only the development payment provider.
2. Verify the confirmed purchase and receipt in Customer, and verify `120000000` gross, `6000000` commission and `114000000` net in Merchant. In Customer repay the three outstanding `30000000` IRR installments using simulated payments; verify utilization returns to zero and available credit to `200000000` IRR.
3. In Backoffice request the simulated PSP deposit for verified receipts. Wait for their posting references. Prepare the merchant's settlement batch, then approve it from the separate approver's browser session. Wait for its simulated payout and verify the corresponding Backoffice and Merchant records.
4. Review the purchase journal in Backoffice: `90000000` IRR receivable and `30000000` IRR clearing versus `114000000` IRR merchant payable and `6000000` IRR deferred commission. Check the related journals and run the Backoffice Ledger integrity verification and reconciliation. Treat reported differences as findings, not as permission to edit journals.
