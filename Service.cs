using System.Globalization;
using System.Security.Cryptography;
using System.Collections.Concurrent;
using Row = System.Collections.Generic.Dictionary<string, object?>;

sealed class Service(Repository db)
{
    static readonly ConcurrentDictionary<string, long> Sessions = new();
    public long Owner(string token) => Sessions.TryGetValue(token, out var id)
        ? id : throw new Problem(401, "Требуется вход");
    public void Logout(string token) => Sessions.TryRemove(token, out _);

    static void Check(bool valid, string message)
    {
        if (!valid) throw new Problem(422, message);
    }
    static string Name(string? value)
    {
        Check(value?.Trim().Length is > 0 and <= 60, "Название должно содержать 1–60 символов");
        return value!.Trim();
    }
    static byte[] Hash(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 600000, HashAlgorithmName.SHA256, 32);

    public object Auth(Credentials input, bool register)
    {
        string login = Name(input.Login).ToLowerInvariant();
        Check(input.Password?.Length is >= 8 and <= 128, "Длина пароля от 8 до 128 символов");
        if (register)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(16);
            db.Execute("INSERT INTO users(login,salt,digest) VALUES(@p0,@p1,@p2)",
                login, salt, Hash(input.Password!, salt));
            return new { id = db.LastId(), login };
        }
        var user = db.Query("SELECT * FROM users WHERE login=@p0", login).FirstOrDefault();
        if (user == null || !CryptographicOperations.FixedTimeEquals((byte[])user["digest"]!,
            Hash(input.Password!, (byte[])user["salt"]!)))
            throw new Problem(401, "Неверный логин или пароль");
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        Sessions[token] = (long)user["id"]!;
        return new { token };
    }

    public Row Me(long u) => db.One("SELECT id,login FROM users WHERE id=@p0", u);
    public List<Row> Accounts(long u) => db.Query("SELECT * FROM balances WHERE owner=@p0", u);
    public Row Add(long u, Account a)
    {
        Check(a.Opening is >= 0 and <= 1000000000000, "Некорректный начальный баланс");
        db.Execute("INSERT INTO accounts(owner,name,opening) VALUES(@p0,@p1,@p2)", u, Name(a.Name), a.Opening);
        return db.Get("balances", u, db.LastId());
    }
    public List<Row> Categories(long u) => db.Query("SELECT * FROM categories WHERE owner=@p0", u);
    public Row Add(long u, Category c)
    {
        Check(c.Kind is "expense" or "income", "Тип expense или income");
        db.Execute("INSERT INTO categories(owner,name,kind) VALUES(@p0,@p1,@p2)", u, Name(c.Name), c.Kind);
        return db.Get("categories", u, db.LastId());
    }

    static void Date(string? value) => Check(DateOnly.TryParseExact(value, "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _), "Ожидается дата ГГГГ-ММ-ДД");
    public List<Row> Entries(long u, string? from, string? to, long? categoryId, string? kind)
    {
        from ??= "0001-01-01";
        to ??= "9999-12-31";
        Date(from);
        Date(to);
        Check(string.CompareOrdinal(from, to) <= 0, "Начало периода позже окончания");
        Check(kind is null or "income" or "expense", "Неизвестный тип");
        if (categoryId.HasValue) db.Get("categories", u, categoryId.Value);
        return db.Query("""
            SELECT * FROM ledger WHERE owner=@p0 AND day BETWEEN @p1 AND @p2
            AND (@p3 IS NULL OR category_id=@p3) AND (@p4 IS NULL OR kind=@p4)
            ORDER BY day DESC,id DESC
            """, u, from, to, categoryId, kind);
    }

    public Row EntryById(long u, long id) => db.Get("ledger", u, id);
    public object Change(long u, long? id, Entry? item)
    {
        using var tx = db.Begin();
        if (id.HasValue) EntryById(u, id.Value);
        if (item == null)
            db.Execute("DELETE FROM transactions WHERE owner=@p0 AND id=@p1", u, id);
        else
        {
            Date(item.Day);
            Check(item.Amount is > 0 and <= 1000000000000, "Проверьте сумму в копейках");
            Check(item.Note?.Length <= 240, "Комментарий до 240 символов");
            db.Get("accounts", u, item.AccountId);
            db.Get("categories", u, item.CategoryId);
            db.Execute(id == null
                ? "INSERT INTO transactions(owner,account_id,category_id,amount,day,note) VALUES(@p0,@p1,@p2,@p3,@p4,@p5)"
                : "UPDATE transactions SET account_id=@p1,category_id=@p2,amount=@p3,day=@p4,note=@p5 WHERE owner=@p0 AND id=@p6",
                u, item.AccountId, item.CategoryId, item.Amount, item.Day, item.Note, id);
            id ??= db.LastId();
        }
        // Перенос может затронуть сразу два счёта. Проверяем оба до фиксации.
        if (Accounts(u).Any(a => (long)a["balance"]! < 0))
            throw new Problem(409, "Недостаточно средств");
        object result = item == null ? new { deleted = id } : EntryById(u, id!.Value);
        tx.Commit();
        return result;
    }

    public object Summary(long u, string? from, string? to)
    {
        var groups = Entries(u, from, to, null, null)
            .GroupBy(r => new { id = r["category_id"], name = r["category"], kind = (string)r["kind"]! })
            .Select(g => new { g.Key.id, g.Key.name, g.Key.kind, total = g.Sum(r => (long)r["amount"]!) }).ToList();
        long income = groups.Where(g => g.kind == "income").Sum(g => g.total);
        long expense = groups.Where(g => g.kind == "expense").Sum(g => g.total);
        return new { income, expense, net = income - expense, groups };
    }
    static void Month(string month) => Check(month?.Length == 7 &&
        DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
        DateTimeStyles.None, out _), "Ожидается месяц ГГГГ-ММ");

    public object SetBudget(long u, BudgetInput b)
    {
        Month(b.Month);
        Check(b.Cap is > 0 and <= 1000000000000, "Лимит должен быть от 1 до 10¹² копеек");
        Check((string)db.Get("categories", u, b.CategoryId)["kind"]! == "expense",
            "Лимит доступен только для расходов");
        db.Execute("""
            INSERT INTO budgets(owner,category_id,month,cap) VALUES(@p0,@p1,@p2,@p3)
            ON CONFLICT(owner,category_id,month) DO UPDATE SET cap=excluded.cap
            """, u, b.CategoryId, b.Month, b.Cap);
        return Budgets(u, b.Month).Single(r => (long)r["category_id"]! == b.CategoryId);
    }

    public List<Row> Budgets(long u, string month)
    {
        Month(month);
        return db.Query("""
            WITH usage AS (
                SELECT b.id,b.month,b.category_id,c.name,b.cap,COALESCE(SUM(t.amount),0) AS spent
                FROM budgets b JOIN categories c ON c.id=b.category_id
                LEFT JOIN transactions t ON t.category_id=b.category_id AND substr(t.day,1,7)=b.month
                WHERE b.owner=@p0 AND b.month=@p1 GROUP BY b.id
            )
            SELECT *, max(cap-spent,0) AS remaining, max(spent-cap,0) AS overrun,
                CASE WHEN spent>cap THEN 'exceeded' WHEN spent=cap THEN 'reached'
                     ELSE 'within' END AS status FROM usage ORDER BY id
            """, u, month);
    }

    public object Monthly(long u, string month)
    {
        Month(month);
        using var snapshot = db.Begin();
        var limits = Budgets(u, month);
        var totals = db.One("""
            SELECT COALESCE(SUM(amount) FILTER (WHERE kind='income'),0) AS income,
                   COALESCE(SUM(amount) FILTER (WHERE kind='expense'),0) AS expense
            FROM ledger WHERE owner=@p0 AND day BETWEEN @p1 AND @p2
            """, u, month + "-01", month + "-31");
        snapshot.Commit();
        long income = (long)totals["income"]!, expense = (long)totals["expense"]!;
        // Остаток одной категории не компенсирует превышение в другой.
        return new {
            month, income, expense, net = income - expense,
            unbudgeted = expense - limits.Sum(x => (long)x["spent"]!),
            remaining = limits.Sum(x => (long)x["remaining"]!),
            overrun = limits.Sum(x => (long)x["overrun"]!),
            limits
        };
    }

    public object RemoveBudget(long u, long id)
    {
        db.Get("budgets", u, id);
        db.Execute("DELETE FROM budgets WHERE owner=@p0 AND id=@p1", u, id);
        return new { deleted = id };
    }
}

