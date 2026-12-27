import { test, url } from '../e2e/browser'
import { prepareOperations } from '../e2e/operations-fixture'
import { writeFile } from 'node:fs/promises'

test('prepare synthetic prerequisites without making a purchase', async ({
  browser,
  page,
  context,
}) => {
  if (process.env.RY_BNPL_DEMO !== 'prepare-local')
    throw new Error('Use scripts/prepare-bnpl-demo.sh')
  test.setTimeout(600_000)
  const approver = await browser.newContext({ locale: 'fa-IR', timezoneId: 'Asia/Tehran' })
  try {
    const { customer, mobile, sale, day } = await prepareOperations(
      page,
      await context.newPage(),
      await approver.newPage(),
    )
    await writeFile(
      'artifacts/bnpl-demo/access.json',
      JSON.stringify(
        {
          businessDate: day,
          customerNumber: customer.customerNumber,
          customerMobile: mobile,
          customerUrl: url('customer'),
          merchantUrl: url('merchant'),
          merchantId: sale.profile.id,
          merchantUsername: sale.owner.username,
          merchantTemporaryPassword: sale.owner.password,
          branchId: sale.branch.id,
          terminalId: sale.terminal.id,
        },
        null,
        2,
      ) + '\n',
      { flag: 'wx', mode: 0o600 },
    )
  } finally {
    await approver.close()
  }
})
