namespace JossSteel.Application;

public static class RecordNames
{
    public static string Draft(string project, int number) => $"{project.Trim()} - Draft {number}";
    public static string Quotation(string project, int number) => $"{project.Trim()} - Quotation {number}";
}
