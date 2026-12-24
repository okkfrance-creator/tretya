using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Data.Sqlite;
using Microsoft.OpenApi.Models;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.InputEncoding = System.Text.Encoding.UTF8;
bool testing = args.Contains("--test");
string testPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
if (testing) Environment.SetEnvironmentVariable("BUDGET_DB", testPath);
string url = "http://127.0.0.1:" + (Environment.GetEnvironmentVariable("BUDGET_PORT") ?? "5187");
using (var db = new Repository())
    db.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "schema.sql")));
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(url);
builder.Logging.ClearProviders();
builder.Services.AddScoped<Repository>();
builder.Services.AddScoped<Service>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o => {
    o.SwaggerDoc("v1", new() { Title = "Личный бюджет • суммы в копейках", Version = "v1" });
    o.AddSecurityDefinition("Bearer", new() { Type = SecuritySchemeType.Http, Scheme = "bearer" });
    o.AddSecurityRequirement(new() {
        [new OpenApiSecurityScheme { Reference = new() { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>()
    });
});
var app = builder.Build();
app.UseSwagger();
app.UseSwaggerUI();
app.Use(async (ctx, next) => {
    try
    {
        if (ctx.Request.Path != "/register" && ctx.Request.Path != "/login")
        {
            var header = ctx.Request.Headers.Authorization.ToString();
            var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : "";
            ctx.Items["owner"] = ctx.RequestServices.GetRequiredService<Service>().Owner(token);
            ctx.Items["token"] = token;
        }
        await next();
        if (ctx.Response.StatusCode >= 400 && !ctx.Response.HasStarted)
            await Error(ctx, ctx.Response.StatusCode, "Проверьте адрес, метод и формат запроса");
    }
    catch (Problem e) { await Error(ctx, e.Status, e.Message); }
    catch (BadHttpRequestException e) { await Error(ctx, e.StatusCode, "Некорректный запрос"); }
    catch (SqliteException e) when (e.SqliteErrorCode == 19)
    { await Error(ctx, 409, "Такая запись уже существует или нарушена связь данных"); }
    catch (Exception e)
    {
        Console.Error.WriteLine(e.GetType().Name + ": " + e.Message);
        await Error(ctx, 500, "Ошибка сервера");
    }
});
static Task Error(HttpContext c, int status, string error)
{
    c.Response.StatusCode = status;
    return c.Response.WriteAsJsonAsync(new { status, error });
}
static long U(HttpContext c) => (long)c.Items["owner"]!;
static IResult Created(object row) => Results.Json(row, statusCode: 201);

app.MapPost("/register", (Credentials x, Service s) => Created(s.Auth(x, true)));
app.MapPost("/login", (Credentials x, Service s) => s.Auth(x, false));
app.MapPost("/logout", (HttpContext c, Service s) => {
    s.Logout((string)c.Items["token"]!);
    return Results.Ok(new { loggedOut = true });
});
app.MapGet("/me", (HttpContext c, Service s) => s.Me(U(c)));
app.MapGet("/accounts", (HttpContext c, Service s) => s.Accounts(U(c)));
app.MapPost("/accounts", (HttpContext c, Service s, Account x) => Created(s.Add(U(c), x)));
app.MapGet("/categories", (HttpContext c, Service s) => s.Categories(U(c)));
app.MapPost("/categories", (HttpContext c, Service s, Category x) => Created(s.Add(U(c), x)));
app.MapGet("/transactions", (HttpContext c, Service s, string? from, string? to, long? categoryId, string? kind) =>
    s.Entries(U(c), from, to, categoryId, kind));
app.MapGet("/transactions/{id}", (HttpContext c, Service s, long id) => s.EntryById(U(c), id));
app.MapPost("/transactions", (HttpContext c, Service s, Entry x) => Created(s.Change(U(c), null, x)));
app.MapPut("/transactions/{id}", (HttpContext c, Service s, long id, Entry x) => s.Change(U(c), id, x));
app.MapDelete("/transactions/{id}", (HttpContext c, Service s, long id) => s.Change(U(c), id, null));
app.MapGet("/summary", (HttpContext c, Service s, string? from, string? to) => s.Summary(U(c), from, to));
app.MapPut("/budgets", (HttpContext c, Service s, BudgetInput x) => s.SetBudget(U(c), x));
app.MapGet("/budgets", (HttpContext c, Service s, string month) => s.Budgets(U(c), month));
app.MapDelete("/budgets/{id}", (HttpContext c, Service s, long id) => s.RemoveBudget(U(c), id));
app.MapGet("/monthly", (HttpContext c, Service s, string month) => s.Monthly(U(c), month));
await app.StartAsync();
Console.WriteLine($"Личный бюджет   •   {url}/swagger");
if (args.Contains("--api")) await app.WaitForShutdownAsync();
else
{
    try { if (testing) await ApiTests.Run(url); else await Menu.Run(url); }
    finally
    {
        await app.StopAsync();
        if (testing)
        {
            SqliteConnection.ClearAllPools();
            File.Delete(testPath);
        }
    }
}




