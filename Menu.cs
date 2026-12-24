using System.Net.Http.Json;
using System.Text.Json;
using System.Globalization;

static class Menu
{
    static string Ask(string prompt)
    {
        Console.Write(prompt + ": ");
        return Console.ReadLine()?.Trim() ?? throw new EndOfStreamException();
    }

    static long Id(string name) => long.Parse(Ask("ID " + name));
    static long Money(string name)
    {
        decimal n = decimal.Parse(Ask(name + " (руб.)").Replace(',', '.'), CultureInfo.InvariantCulture);
        if (n * 100 != decimal.Truncate(n * 100)) throw new FormatException();
        return checked((long)(n * 100));
    }
    static string Kind() => Ask("1 — расход, 2 — доход") switch
    {
        "1" => "expense", "2" => "income", _ => throw new FormatException()
    };
    static Entry ReadEntry() => new(Id("счёта"), Id("категории"), Money("Сумма"),
        Ask("Дата ГГГГ-ММ-ДД"), Ask("Комментарий"));
    static string Period() => "?from=" + Uri.EscapeDataString(Ask("С ГГГГ-ММ-ДД")) +
        "&to=" + Uri.EscapeDataString(Ask("По ГГГГ-ММ-ДД"));

    public static async Task Run(string url)
    {
        using var client = new HttpClient { BaseAddress = new Uri(url) };
        async Task<bool> Send(string method, string path, object? body = null)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (body != null) request.Content = JsonContent.Create(body);
            using var response = await client.SendAsync(request);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var data = doc.RootElement;
            if (!response.IsSuccessStatusCode)
                Console.WriteLine("Ошибка: " + data.GetProperty("error").GetString());
            else if (path == "/login")
            {
                client.DefaultRequestHeaders.Authorization = new("Bearer", data.GetProperty("token").GetString());
                Console.WriteLine("Вход выполнен.");
            }
            else Print(data);
            return response.IsSuccessStatusCode;
        }

        while (true)
        {
            try
            {
                if (client.DefaultRequestHeaders.Authorization == null)
                {
                    var choice = Ask("\n1 Регистрация    2 Вход    0 Завершить\nВыбор");
                    if (choice == "0") break;
                    if (choice is not ("1" or "2")) continue;
                    var user = new Credentials(Ask("Логин"), Password());
                    if (choice == "1" && !await Send("POST", "/register", user)) continue;
                    await Send("POST", "/login", user);
                    continue;
                }
                Console.WriteLine("""
                    
                    1  Счета          2  Новый счёт       3  Категории     4  Новая категория
                    5  Операции       6  Добавить         7  Изменить      8  Удалить
                    9  Сводка        10  Фильтр          99  Сменить пользователя
                    11 Установить лимит    12 Бюджеты    13 Удалить лимит
                    14 Отчёт за месяц       0 Завершить
                    """);
                switch (Ask("Выбор"))
                {
                    case "0": return;
                    case "1": await Send("GET", "/accounts"); break;
                    case "2": await Send("POST", "/accounts", new Account(Ask("Название"), Money("Начальный баланс"))); break;
                    case "3": await Send("GET", "/categories"); break;
                    case "4": await Send("POST", "/categories", new Category(Ask("Название"), Kind())); break;
                    case "5": await Send("GET", "/transactions"); break;
                    case "6": await Send("POST", "/transactions", ReadEntry()); break;
                    case "7": await Send("PUT", "/transactions/" + Id("операции"), ReadEntry()); break;
                    case "8": await Send("DELETE", "/transactions/" + Id("операции")); break;
                    case "9": await Send("GET", "/summary" + Period()); break;
                    case "10":
                        string filter = Period();
                        var category = Ask("ID категории или Enter");
                        if (category != "") filter += "&categoryId=" + long.Parse(category);
                        if (Ask("Фильтр по типу? 1 — да, Enter — нет") == "1") filter += "&kind=" + Kind();
                        await Send("GET", "/transactions" + filter);
                        break;
                    case "11":
                        await Send("PUT", "/budgets", new BudgetInput(Id("категории"), Ask("Месяц ГГГГ-ММ"), Money("Лимит")));
                        break;
                    case "12": await Send("GET", "/budgets?month=" + Uri.EscapeDataString(Ask("Месяц ГГГГ-ММ"))); break;
                    case "13": await Send("DELETE", "/budgets/" + Id("лимита")); break;
                    case "14": await Send("GET", "/monthly?month=" + Uri.EscapeDataString(Ask("Месяц ГГГГ-ММ"))); break;
                    case "99":
                        await Send("POST", "/logout");
                        client.DefaultRequestHeaders.Authorization = null;
                        break;
                    default: Console.WriteLine("Нет такого пункта."); break;
                }
            }
            catch (EndOfStreamException) { return; }
            catch (Exception e) when (e is FormatException or OverflowException)
            { Console.WriteLine("Проверьте номер, тип или сумму (не более двух знаков после запятой)."); }
        }
    }

    static string Password()
    {
        if (Console.IsInputRedirected) return Ask("Пароль");
        Console.Write("Пароль (8–128 символов): ");
        var password = "";
        while (true)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return password; }
            if (key.Key == ConsoleKey.Backspace && password.Length > 0) password = password[..^1];
            else if (!char.IsControl(key.KeyChar)) password += key.KeyChar;
        }
    }

    static void Print(JsonElement data)
    {
        if (data.ValueKind == JsonValueKind.Array)
        {
            if (data.GetArrayLength() == 0) Console.WriteLine("Нет записей.");
            foreach (var row in data.EnumerateArray()) Print(row);
            return;
        }
        foreach (var p in data.EnumerateObject())
        {
            if (p.Name == "owner") continue;
            if (p.Name == "limits") { Console.WriteLine("\nБюджеты по категориям"); Print(p.Value); continue; }
            if (p.Name == "groups") { Console.WriteLine(); Print(p.Value); continue; }
            string title = p.Name switch {
                "name" => "Название", "opening" => "Начало", "balance" => "Баланс",
                "amount" => "Сумма", "day" => "Дата", "category" => "Категория",
                "account_id" => "Счёт", "category_id" => "ID категории", "note" => "Описание",
                "kind" => "Тип", "income" => "Доход", "expense" => "Расход", "net" => "Итог",
                "unbudgeted" => "Расходы без лимита", "cap" => "Лимит", "spent" => "Потрачено", "remaining" => "Остаток", "overrun" => "Перерасход",
                "month" => "Месяц", "status" => "Статус", "total" => "Всего", "deleted" => "Удалено", _ => p.Name };
            if (p.Name == "delta") continue;
            string value = p.Name is "opening" or "balance" or "amount" or "income" or "expense" or "net" or "total" or "cap" or "spent" or "remaining" or "overrun" or "unbudgeted"
                ? $"{p.Value.GetInt64()/100m:F2} ₽" : p.Value.ToString();
            if (p.Name == "status") value = value switch { "within" => "В пределах", "reached" => "Исчерпан", _ => "Превышен" };
            Console.Write($"{title}: {value}   ");
        }
        Console.WriteLine();
    }
}


