namespace RY.Identity.Domain;

internal sealed record Permission(string Code, string Name, string Description);

internal static class Permissions
{
    internal const string UsersRead = "identity.users.read", UsersCreate = "identity.users.create",
        UsersUpdate = "identity.users.update", UsersSuspend = "identity.users.suspend",
        UsersActivate = "identity.users.activate", ManageRoles = "identity.users.manage_roles",
        RolesRead = "identity.roles.read", RolesCreate = "identity.roles.create",
        RolesUpdate = "identity.roles.update", Assign = "identity.roles.assign",
        SessionsRead = "identity.sessions.read", SessionsRevoke = "identity.sessions.revoke";

    internal static readonly Permission[] Catalog =
    [
        new(UsersRead, "مشاهده کاربران", "مشاهده فهرست و مشخصات کاربران اداری"),
        new(UsersCreate, "ایجاد کاربر", "تعریف کاربر اداری با رمز موقت"),
        new(UsersUpdate, "ویرایش کاربر", "تغییر مشخصات کاربر اداری"),
        new(UsersSuspend, "تعلیق کاربر", "مسدود کردن دسترسی کاربر اداری"),
        new(UsersActivate, "فعال‌سازی کاربر", "بازگرداندن دسترسی کاربر اداری"),
        new(ManageRoles, "مدیریت نقش کاربر", "تغییر مجموعه نقش‌های کاربر اداری"),
        new(RolesRead, "مشاهده نقش‌ها", "مشاهده نقش‌ها و فهرست مجوزها"),
        new(RolesCreate, "ایجاد نقش", "تعریف نقش اداری جدید"),
        new(RolesUpdate, "ویرایش نقش", "تغییر نام و مجوزهای نقش سفارشی"),
        new(Assign, "تخصیص نقش", "اعطای نقش در محدوده مجوزهای خود"),
        new(SessionsRead, "مشاهده نشست‌ها", "مشاهده نشست‌های فعال حساب"),
        new(SessionsRevoke, "لغو نشست‌ها", "پایان دادن به نشست‌های فعال حساب"),
        new("customers.read", "مشاهده مشتریان", "مشاهده اطلاعات عمومی و وضعیت مشتری"),
        new("customers.read_sensitive", "داده حساس مشتری", "مشاهده اطلاعات هویتی بدون پوشش"),
        new("customers.update", "ویرایش مشتری", "اصلاح مشخصات مشتری"),
        new("customers.suspend", "تعلیق مشتری", "قطع دسترسی مشتری به سامانه"),
        new("customers.activate", "فعال‌سازی مشتری", "رفع تعلیق حساب مشتری"),
        new("customers.documents.read", "مشاهده مدارک", "دسترسی به تصویر مدارک هویتی"),
        new("customers.documents.review", "بررسی مدارک", "ثبت نتیجه بررسی مدرک هویتی"),
        new("customers.kyc.read", "مشاهده احراز هویت", "مشاهده پرونده‌های احراز هویت"),
        new("customers.kyc.review", "بررسی احراز هویت", "پذیرش پرونده برای بررسی"),
        new("customers.kyc.approve", "تأیید هویت", "ثبت تأیید نهایی احراز هویت"),
        new("customers.kyc.reject", "رد احراز هویت", "ثبت رد نهایی پرونده"),
        new("customers.kyc.request_changes", "درخواست اصلاح", "بازگرداندن پرونده برای تکمیل"),
        new("audit.read", "مشاهده رویدادها", "مرور سوابق ثبت‌شده در سامانه"),
        new("audit.read_sensitive", "جزئیات رویداد", "دسترسی به جزئیات حساس رویدادها"),
        new("system.health.read", "سلامت سامانه", "مشاهده وضعیت سرویس‌ها"),
        new("system.modules.read", "ماژول‌ها", "مشاهده فهرست ماژول‌های سامانه"),
        new("merchants.read", "مشاهده پذیرندگان", "مشاهده فهرست و مشخصات پذیرندگان"),
        new("merchants.read_sensitive", "داده حساس پذیرنده", "مشاهده مشخصات هویتی بدون پوشش"),
        new("merchants.create", "ایجاد پذیرنده", "ثبت پرونده پذیرنده جدید"),
        new("merchants.update", "ویرایش پذیرنده", "تغییر مشخصات و تکمیل پرونده پذیرنده"),
        new("merchants.approve", "تأیید پذیرنده", "بررسی و تصمیم‌گیری درباره فعال‌سازی پذیرنده"),
        new("merchants.suspend", "تعلیق پذیرنده", "توقف یا بازگرداندن دسترسی عملیاتی پذیرنده"),
        new("merchants.categories.manage", "مدیریت دسته‌بندی‌ها", "تعریف و ویرایش دسته‌بندی‌های کسب‌وکار"),
        new("merchants.branches.manage", "مدیریت شعب پذیرنده", "تعریف، ویرایش و تغییر وضعیت شعب"),
        new("merchants.terminals.manage", "مدیریت ترمینال‌ها", "تعریف، ویرایش و تغییر وضعیت ترمینال‌ها"),
        new("merchants.contracts.manage", "مدیریت قراردادهای پذیرنده", "تنظیم قراردادها، کارمزد و شرایط تسویه"),
        new("merchants.accounts.manage", "مدیریت حساب‌های پذیرنده", "ثبت و تغییر حساب‌های تسویه"),
        new("merchants.accounts.approve", "تأیید حساب تسویه", "بررسی و تصمیم‌گیری درباره حساب تسویه"),
        new("merchants.documents.read", "مشاهده مدارک پذیرنده", "دسترسی به مدارک خصوصی پذیرنده"),
        new("merchants.documents.manage", "مدیریت مدارک پذیرنده", "بارگذاری و ثبت نسخه جدید مدارک پذیرنده"),
        new("merchants.documents.review", "بررسی مدارک پذیرنده", "ثبت نتیجه بررسی مدارک پذیرنده"),
        new("merchants.users.manage", "مدیریت کاربران پذیرنده", "ایجاد کاربر، مدیریت عضویت و لغو نشست‌های پذیرنده"),
        new("organizations.read", "مشاهده سازمان‌ها", "مشاهده فهرست و مشخصات سازمان‌ها"),
        new("organizations.manage", "مدیریت سازمان‌ها", "تعریف، ویرایش و تغییر وضعیت سازمان"),
        new("organizations.contracts.manage", "مدیریت قراردادهای سازمانی", "ثبت، بررسی و تغییر وضعیت قرارداد سازمانی"),
        new("organizations.programs.manage", "مدیریت طرح‌های سازمانی", "تنظیم طرح‌های اعتباری سازمان"),
        new("organizations.employees.manage", "مدیریت کارکنان", "ثبت و تغییر وضعیت کارکنان سازمان"),
        new("organizations.employees.import", "ورود گروهی کارکنان", "پیش‌نمایش و ثبت گروهی کارکنان از فایل اکسل"),
        new("organizations.memberships.review", "بررسی عضویت سازمانی", "رسیدگی به مغایرت‌ها و بررسی پیوند عضویت"),
        new("finance.accounts.read", "مشاهده حساب‌ها", "مرور سرفصل‌ها و سابقه تغییر حساب‌ها"),
        new("finance.accounts.manage", "مدیریت حساب‌ها", "ایجاد سرفصل و ویرایش مشخصات مجاز حساب"),
        new("finance.parties.read", "مشاهده طرف‌های حساب", "مرور شناسه‌ها و وضعیت طرف‌های حساب"),
        new("finance.parties.manage", "مدیریت طرف‌های حساب", "ثبت طرف حساب در دفتر کل"),
        new("finance.journals.read", "مشاهده اسناد", "مرور اسناد حسابداری، آرتیکل‌ها و سوابق تصمیم‌ها"),
        new("finance.journals.create", "تنظیم سند", "ایجاد، ویرایش و لغو پیش‌نویس سند دستی"),
        new("finance.journals.submit", "ارسال سند", "ارسال پیش‌نویس برای تأیید"),
        new("finance.journals.approve", "تأیید سند", "تأیید و ثبت قطعی سند تنظیم‌شده توسط فرد دیگر"),
        new("finance.journals.reject", "رد سند", "رد سند در انتظار تأیید با ثبت دلیل"),
        new("finance.reversals.request", "درخواست برگشت", "درخواست سند معکوس برای سند قطعی"),
        new("finance.reversals.approve", "تأیید برگشت", "تأیید سند معکوس درخواستی فرد دیگر"),
        new("finance.periods.read", "مشاهده دوره‌ها", "مرور بازه و وضعیت دوره‌های مالی"),
        new("finance.periods.manage", "مدیریت دوره‌ها", "تعریف دوره مالی"),
        new("finance.periods.close", "بستن دوره", "جلوگیری از ثبت سند جدید در دوره مالی"),
        new("finance.reports.read", "مشاهده گزارش‌های مالی", "مرور دفتر کل، گردش حساب و تراز آزمایشی"),
        new("finance.reports.export", "دریافت گزارش مالی", "دریافت خروجی اکسل گزارش‌های مالی"),
        new("finance.integrity.read", "مشاهده مغایرت‌ها", "مرور نتیجه کنترل یکپارچگی دفتر کل"),
        new("finance.integrity.execute", "کنترل یکپارچگی", "اجرای کنترل یکپارچگی دفتر کل"),
        new("finance.balances.rebuild", "بازسازی مانده‌ها", "محاسبه دوباره مانده‌ها از روی اسناد قطعی"),
        new("products.read", "مشاهده محصولات", "مشاهده نسخه‌ها و پیش‌نمایش محصولات اعتباری"),
        new("products.manage", "تنظیم محصولات", "تعریف محصول و آماده‌سازی نسخه برای تأیید"),
        new("products.approve", "تأیید محصولات", "تصمیم‌گیری درباره فعال‌سازی یا تعلیق محصول"),
        new("risk.policies.read", "مشاهده سیاست ریسک", "مشاهده سیاست‌ها و قواعد نسخه‌بندی‌شده"),
        new("risk.policies.manage", "تنظیم سیاست ریسک", "تعریف و ارسال سیاست آزمایشی برای تأیید"),
        new("risk.policies.approve", "تأیید سیاست ریسک", "تصمیم‌گیری درباره نسخه سیاست ریسک"),
        new("risk.assessments.read", "مشاهده ارزیابی", "مشاهده نتیجه و شواهد ارزیابی آزمایشی"),
        new("risk.simulate", "شبیه‌سازی ریسک", "اجرای ارزیابی غیرالزام‌آور"),
        new("credit.applications.read", "مشاهده درخواست اعتبار", "مرور درخواست‌ها و تصمیم‌های اعتبار"),
        new("credit.applications.review", "بررسی درخواست اعتبار", "ارجاع و بررسی درخواست اعتبار"),
        new("credit.applications.approve", "تأیید درخواست اعتبار", "تصمیم تأیید و فعال‌سازی اعتبار آزمایشی"),
        new("credit.applications.reject", "رد درخواست اعتبار", "رد درخواست با ثبت دلیل"),
        new("credit.facilities.read", "مشاهده خطوط اعتباری", "مرور خطوط و گردش ظرفیت اعتبار"),
        new("credit.facilities.freeze", "توقف اعتبار", "توقف یا بازگرداندن امکان مصرف اعتبار"),
        new("credit.facilities.adjust", "درخواست تغییر اعتبار", "درخواست تغییر سقف یا مسدودسازی بخشی از اعتبار"),
        new("credit.adjustments.approve", "تأیید تغییر اعتبار", "تأیید درخواست تغییر توسط فرد دیگر"),
        new("credit.reservations.read", "مشاهده رزرو اعتبار", "مرور رزروها و وضعیت آن‌ها"),
        new("credit.exposure.read", "مشاهده تعهدات اعتباری", "مرور ظرفیت و مانده مواجهه اعتباری"),
        new("credit.integrity.execute", "کنترل یکپارچگی اعتبار", "تطبیق وضعیت اعتبار با گردش ثبت‌شده"),
        new("orders.read", "مشاهده سفارش‌ها", "مرور سفارش و شناسه‌های عملیات مرتبط"),
        new("payments.read", "مشاهده پرداخت‌ها", "مرور سوابق و مدارک پرداخت آزمایشی"),
        new("payments.inquire", "استعلام پرداخت", "استعلام نتیجه ثبت‌شده در ارائه‌دهنده آزمایشی"),
        new("payments.deposit", "ثبت واریز آزمایشی", "درخواست تطبیق پرداخت تأییدشده با واریز شبیه‌سازی‌شده"),
        new("payments.refund.retry", "تلاش مجدد بازپرداخت", "تلاش مجدد مجاز برای پرداخت نقدی ناموفق بازپرداخت مشتری"),
        new("payments.resolve", "تعیین تکلیف پرداخت", "ثبت تصمیم مجاز برای نتیجه پرداخت نامشخص؛ اعمال نتیجه توسط worker توسعه"),
        new("lending.read", "مشاهده قراردادهای اعتباری", "مرور برنامه اقساط و مانده اصل قرارداد"),
        new("settlement.read", "مشاهده تسویه", "مشاهده مطالبات پذیرندگان"),
        new("settlement.prepare", "تهیه دسته تسویه", "انتخاب مطالبات قابل پرداخت"),
        new("settlement.approve", "تأیید تسویه", "بررسی و تأیید دسته تسویه"),
        new("treasury.read", "مشاهده خزانه", "مرور منابع و گردش تأمین مالی"),
        new("treasury.prepare", "آماده‌سازی تأمین مالی", "ایجاد درخواست آزمایشی تأمین مالی"),
        new("treasury.approve", "تأیید تأمین مالی", "تأیید درخواست تأمین مالی توسط فرد دیگر"),
        new("reconciliation.review", "بررسی مغایرت", "بررسی و ثبت نتیجه تطبیق صورت‌حساب آزمایشی"),
        new("reconciliation.resolve", "رسیدگی به مغایرت", "آغاز تحقیق یا ثبت نتیجه مجاز برای مغایرت"),
        new("collections.read", "مشاهده پرونده‌های وصول", "مرور اقساط معوق و تاریخچه پیگیری"),
        new("collections.manage", "پیگیری وصول", "ثبت پیگیری و وعده پرداخت آزمایشی"),
        new("crm.customers.lookup", "جست‌وجوی مشتری در پشتیبانی", "جست‌وجوی دقیق مشتری در محدوده مجاز اپراتور"),
        new("crm.customers.read", "مشاهده نمای یکپارچه مشتری", "مشاهده خلاصه مشتری در محدوده مجاز اپراتور"),
        new("crm.customers.kyc_read", "مشاهده وضعیت احراز هویت در پشتیبانی", "مشاهده وضعیت احراز هویت بدون مدارک یا دلایل تصمیم"),
        new("crm.customers.financial_read", "مشاهده اطلاعات مالی در پشتیبانی", "مشاهده مانده اصل قرارداد و اقساط در محدوده مجاز")
    ];

    internal static readonly string[] All = Catalog.Select(p => p.Code).ToArray();
    internal const string Root = "SuperAdmin";
    private static readonly string[] FinanceRead = ["finance.accounts.read", "finance.parties.read",
        "finance.journals.read", "finance.periods.read", "finance.reports.read"];
    internal static readonly Dictionary<string, string[]> Defaults = new()
    {
        [Root] = All,
        // New capabilities are opt-in for non-root roles, including newly seeded directories.
        ["Administrator"] = All.Where(p => !p.StartsWith("merchants.", StringComparison.Ordinal) &&
             !p.StartsWith("organizations.", StringComparison.Ordinal) && !p.StartsWith("finance.", StringComparison.Ordinal) &&
             !p.StartsWith("products.", StringComparison.Ordinal) && !p.StartsWith("risk.", StringComparison.Ordinal) &&
             !p.StartsWith("credit.", StringComparison.Ordinal) && !p.StartsWith("reconciliation.", StringComparison.Ordinal) &&
             !p.StartsWith("collections.", StringComparison.Ordinal) && !p.StartsWith("treasury.", StringComparison.Ordinal) &&
             !p.StartsWith("settlement.", StringComparison.Ordinal) && !p.StartsWith("payments.", StringComparison.Ordinal) &&
              !p.StartsWith("lending.", StringComparison.Ordinal) && !p.StartsWith("orders.", StringComparison.Ordinal) &&
              !p.StartsWith("crm.", StringComparison.Ordinal))
            .Except([RolesCreate, RolesUpdate, "audit.read_sensitive"]).ToArray(),
        ["CustomerSupport"] = ["customers.read", "customers.kyc.read"],
        ["KycReviewer"] = All.Where(p => p.StartsWith("customers.") &&
            p is not ("customers.suspend" or "customers.activate" or "customers.update")).ToArray(),
        ["OperationsOfficer"] = ["customers.read", "customers.suspend", "customers.activate", SessionsRead, SessionsRevoke],
        ["Auditor"] = ["customers.read", "customers.kyc.read", "audit.read"],
        ["FinancialViewer"] = FinanceRead,
        ["Accountant"] = [.. FinanceRead, "finance.journals.create", "finance.journals.submit", "finance.reversals.request"],
        ["FinancialApprover"] = [.. FinanceRead, "finance.journals.approve", "finance.journals.reject", "finance.reversals.approve"],
        ["FinanceManager"] = [.. FinanceRead, "finance.accounts.manage", "finance.parties.manage", "finance.periods.manage",
            "finance.periods.close", "finance.reports.export", "finance.integrity.read", "finance.integrity.execute"],
        ["FinancialAuditor"] = [.. FinanceRead, "finance.reports.export", "finance.integrity.read"],
        ["PaymentOperator"] = ["orders.read", "payments.read", "payments.inquire", "payments.deposit", "payments.refund.retry", "payments.resolve"],
        ["LendingOfficer"] = ["lending.read"],
        ["SettlementOperator"] = ["settlement.read", "settlement.prepare"],
        ["SettlementApprover"] = ["settlement.read", "settlement.approve"],
        ["TreasuryOperator"] = ["treasury.read", "treasury.prepare"],
        ["TreasuryApprover"] = ["treasury.read", "treasury.approve"],
        ["ReconciliationOfficer"] = ["reconciliation.review", "reconciliation.resolve"],
        ["CollectionOfficer"] = ["collections.read", "collections.manage"],
        ["ProductManager"] = ["products.read", "products.manage"],
        ["RiskManager"] = ["risk.policies.read", "risk.policies.manage", "risk.assessments.read", "risk.simulate", "products.read"],
        ["CreditOfficer"] = ["credit.applications.read", "credit.applications.review", "credit.facilities.read",
            "credit.facilities.adjust", "risk.assessments.read", "products.read", "customers.read"],
        ["CreditApprover"] = ["credit.applications.read", "credit.applications.approve", "credit.applications.reject",
            "credit.facilities.read", "credit.facilities.freeze", "credit.adjustments.approve", "risk.assessments.read",
            "risk.policies.read", "risk.policies.approve", "products.read", "products.approve", "customers.read"],
        ["CreditAuditor"] = ["credit.applications.read", "credit.facilities.read", "credit.reservations.read",
            "credit.exposure.read", "credit.integrity.execute", "risk.assessments.read", "audit.read"]
    };

    internal static bool MayDelegate(string[] held, IEnumerable<string> requested) =>
        requested.All(p => All.Contains(p) && held.Contains(p));

    internal static bool RemovesLastRoot(bool activeRoot, bool remainsActiveRoot, int activeCount) =>
        activeRoot && !remainsActiveRoot && activeCount <= 1;
}
