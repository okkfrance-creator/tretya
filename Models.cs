record Credentials(string Login, string Password);
record Account(string Name, long Opening = 0);
record Category(string Name, string Kind);
record Entry(long AccountId, long CategoryId, long Amount, string Day, string? Note = "");
class Problem(int status, string message) : Exception(message)
{
    public int Status => status;
}
record BudgetInput(long CategoryId, string Month, long Cap);
