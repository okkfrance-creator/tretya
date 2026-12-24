using System.Net.Http.Json;
using System.Text.Json;

static class ApiTests
{
    public static async Task Run(string url)
    {
        using var client = new HttpClient { BaseAddress = new Uri(url) };
        int n = 0;
        async Task<JsonElement> Test(string method, string path, int expected, object? body = null,
            Func<JsonElement,bool>? check = null)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (body != null) request.Content = JsonContent.Create(body);
            using var result = await client.SendAsync(request);
            string raw = await result.Content.ReadAsStringAsync();
            var json = JsonSerializer.Deserialize<JsonElement>(raw);
            if ((int)result.StatusCode != expected || (check != null && !check(json)) ||
                (expected >= 400 && !json.TryGetProperty("error", out _)))
                throw new Exception($"{path}: {result.StatusCode} {raw}");
            Console.WriteLine($"PASS {++n:00}  {method} {path}  {expected}");
            return json;
        }
        async Task Login(Credentials user)
        {
            var data = await Test("POST", "/login", 200, user);
            client.DefaultRequestHeaders.Authorization = new("Bearer", data.GetProperty("token").GetString());
        }
        var a = new Credentials("alice", "test-demo-1");
        await Test("GET", "/me", 401);
        await Test("POST", "/register", 201, a);
        await Test("POST", "/register", 409, a);
        await Test("POST", "/login", 401, a with { Password = "incorrect" });
        await Login(a);
        await Test("GET", "/me", 200, check: x => x.GetProperty("login").GetString()=="alice");
        await Test("POST", "/accounts", 201, new Account("Карта"));
        await Test("POST", "/categories", 201, new Category("Зарплата","income"));
        await Test("POST", "/categories", 201, new Category("Еда","expense"));
        var budget = new BudgetInput(2, "2026-02", 50000);
        await Test("PUT", "/budgets", 422, budget with { CategoryId=1 });
        await Test("PUT", "/budgets", 200, budget, x => x.GetProperty("remaining").GetInt64()==50000);
        var expense = new Entry(1,2,50000,"2026-02-28");
        await Test("POST", "/transactions", 409, expense);
        await Test("POST", "/transactions", 201, new Entry(1,1,100000,"2026-02-01"));
        await Test("POST", "/transactions", 422, expense with { Amount=-1 });
        await Test("POST", "/transactions", 422, expense with { Day="2026-02-29" });
        await Test("POST", "/transactions", 201, expense);
        const string month = "/budgets?month=2026-02";
        await Test("GET", month, 200, check: x => x[0].GetProperty("status").GetString()=="reached");
        await Test("PUT", "/transactions/2", 200, expense with { Amount=62000 });
        await Test("POST", "/transactions", 201, expense with { Amount=100, Day="2026-03-01" });
        var report = await Test("GET", month, 200, check: x => x[0].GetProperty("overrun").GetInt64()==12000 &&
            x[0].GetProperty("status").GetString()=="exceeded" && x[0].GetProperty("remaining").GetInt64()==0);
        Console.WriteLine(report);
        await Test("DELETE", "/transactions/1", 409);
        await Test("GET", "/accounts", 200, check: x => x[0].GetProperty("balance").GetInt64()==37900);
        await Test("GET", "/transactions?from=2026-02-01&to=2026-02-28&categoryId=2&kind=expense", 200,
            check: x => x.GetArrayLength()==1);
        await Test("GET", "/summary?from=2026-02-01&to=2026-02-28", 200,
            check: x => x.GetProperty("net").GetInt64()==38000 && x.GetProperty("groups").GetArrayLength()==2);
        await Test("GET", "/transactions/abc", 400);
        await Test("GET", "/transactions/999", 404);
        await Test("DELETE", "/transactions/2", 200);
        await Test("GET", month, 200, check: x => x[0].GetProperty("spent").GetInt64()==0);
        await Test("PUT", "/budgets", 200, budget with { Cap=70000 }, x => x.GetProperty("id").GetInt64()==1);
        await Test("DELETE", "/budgets/1", 200);
        await Test("POST", "/logout", 200);
        await Test("GET", "/me", 401);
        var b = new Credentials("bob","test-demo-2");
        await Test("POST", "/register", 201, b);
        await Login(b);
        await Test("GET", "/transactions/1", 404);
        await Test("POST", "/transactions", 404, expense);
        await Test("GET", "/accounts", 200, check: x => x.GetArrayLength()==0);
        await Test("GET", "/swagger/v1/swagger.json", 200, check: x => x.GetProperty("paths").TryGetProperty("/budgets", out _));
        const string monthly = "/monthly?month=2026-02";
        await Test("GET", monthly, 200, check: x => x.GetProperty("income").GetInt64()==0 &&
            x.GetProperty("limits").GetArrayLength()==0);
        await Test("GET", "/monthly?month=2026-13", 422);
        await Test("GET", "/monthly", 400);
        await Login(a);
        await Test("GET", "/summary?from=2026-02-28&to=2026-02-01", 422);
        await Test("PUT", "/budgets", 422, budget with { Cap=0 });
        await Test("POST", "/categories", 201, new Category("Транспорт","expense"));
        await Test("POST", "/categories", 201, new Category("Книги","expense"));
        await Test("POST", "/transactions", 201, expense with { Amount=62000 });
        await Test("POST", "/transactions", 201, expense with { Amount=8000, CategoryId=3 });
        await Test("GET", monthly, 200, check: x => x.GetProperty("unbudgeted").GetInt64()==70000);
        await Test("PUT", "/budgets", 200, budget);
        await Test("PUT", "/budgets", 200, new BudgetInput(4,"2026-02",20000));
        var overview = await Test("GET", monthly, 200, check: x =>
            x.GetProperty("income").GetInt64()==100000 && x.GetProperty("expense").GetInt64()==70000 &&
            x.GetProperty("net").GetInt64()==30000 && x.GetProperty("unbudgeted").GetInt64()==8000 &&
            x.GetProperty("remaining").GetInt64()==20000 && x.GetProperty("overrun").GetInt64()==12000 &&
            x.GetProperty("limits").GetArrayLength()==2);
        Console.WriteLine(overview);
        await Test("GET", "/monthly?month=2026-03", 200, check: x => x.GetProperty("unbudgeted").GetInt64()==100);
        await Login(b);
        await Test("GET", monthly, 200, check: x => x.GetProperty("expense").GetInt64()==0 &&
            x.GetProperty("limits").GetArrayLength()==0);
        await Test("GET", "/swagger/v1/swagger.json", 200, check: x => x.GetProperty("paths").TryGetProperty("/monthly", out _));
        Console.WriteLine($"Проверок пройдено: {n}");
    }
}

