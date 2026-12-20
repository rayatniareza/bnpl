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
        new("organizations.memberships.review", "بررسی عضویت سازمانی", "رسیدگی به مغایرت‌ها و بررسی پیوند عضویت")
    ];

    internal static readonly string[] All = Catalog.Select(p => p.Code).ToArray();
    internal const string Root = "SuperAdmin";
    internal static readonly Dictionary<string, string[]> Defaults = new()
    {
        [Root] = All,
        // New capabilities are opt-in for non-root roles, including newly seeded directories.
        ["Administrator"] = All.Where(p => !p.StartsWith("merchants.", StringComparison.Ordinal) &&
            !p.StartsWith("organizations.", StringComparison.Ordinal))
            .Except([RolesCreate, RolesUpdate, "audit.read_sensitive"]).ToArray(),
        ["CustomerSupport"] = ["customers.read", "customers.kyc.read"],
        ["KycReviewer"] = All.Where(p => p.StartsWith("customers.") &&
            p is not ("customers.suspend" or "customers.activate" or "customers.update")).ToArray(),
        ["OperationsOfficer"] = ["customers.read", "customers.suspend", "customers.activate", SessionsRead, SessionsRevoke],
        ["Auditor"] = ["customers.read", "customers.kyc.read", "audit.read"]
    };

    internal static bool MayDelegate(string[] held, IEnumerable<string> requested) =>
        requested.All(p => All.Contains(p) && held.Contains(p));

    internal static bool RemovesLastRoot(bool activeRoot, bool remainsActiveRoot, int activeCount) =>
        activeRoot && !remainsActiveRoot && activeCount <= 1;
}
