using GestionMsDos.Domain;
using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public sealed class ArticleRepository
{
    private readonly Func<SqliteConnection> _openConnection;
    public ArticleRepository() : this(Database.OpenConnection) { }
    internal ArticleRepository(Func<SqliteConnection> openConnection) => _openConnection = openConnection;

    public List<Article> Search(string search)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Code, FamilyCode, Barcode, Designation,
                   Price0, Price1, Price2, Price3, Price4, Price5, Notes
            FROM Articles
            WHERE $search = ''
               OR Code LIKE $pattern
               OR FamilyCode LIKE $pattern
               OR Barcode LIKE $pattern
               OR Designation LIKE $pattern
            ORDER BY Code COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$search", search.Trim());
        command.Parameters.AddWithValue("$pattern", $"%{search.Trim()}%");

        return ReadArticles(command);
    }

    public List<Article> SearchByCodeAndDesignation(string code, string designation)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Code, FamilyCode, Barcode, Designation,
                   Price0, Price1, Price2, Price3, Price4, Price5, Notes
            FROM Articles
            WHERE ($code = '' OR Code LIKE $codePattern)
              AND ($designation = '' OR Designation LIKE $designationPattern)
            ORDER BY Code COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$code", code.Trim());
        command.Parameters.AddWithValue("$codePattern", $"%{code.Trim()}%");
        command.Parameters.AddWithValue("$designation", designation.Trim());
        command.Parameters.AddWithValue("$designationPattern", $"%{designation.Trim()}%");

        return ReadArticles(command);
    }

    private static List<Article> ReadArticles(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var articles = new List<Article>();
        while (reader.Read())
        {
            articles.Add(new Article
            {
                Code = reader.GetString(0),
                FamilyCode = reader.GetString(1),
                Barcode = reader.GetString(2),
                Designation = reader.GetString(3),
                Price0 = reader.GetDecimal(4),
                Price1 = reader.GetDecimal(5),
                Price2 = reader.GetDecimal(6),
                Price3 = reader.GetDecimal(7),
                Price4 = reader.GetDecimal(8),
                Price5 = reader.GetDecimal(9),
                Notes = reader.GetString(10)
            });
        }

        return articles;
    }

    public void Save(Article article)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Articles
                (Code, FamilyCode, AlphaCode, Barcode, Designation, Price0, Price1, Price2,
                 Price3, Price4, Price5, Notes)
            VALUES
                ($code, $familyCode, $familyCode, $barcode, $designation, $price0, $price1,
                 $price2,                  $price3, $price4, $price5, $notes)
            ON CONFLICT(Code) DO UPDATE SET
                FamilyCode = excluded.FamilyCode,
                AlphaCode = excluded.AlphaCode,
                Barcode = excluded.Barcode,
                Designation = excluded.Designation,
                Price0 = excluded.Price0,
                Price1 = excluded.Price1,
                Price2 = excluded.Price2,
                Price3 = excluded.Price3,
                Price4 = excluded.Price4,
                Price5 = excluded.Price5,
                Notes = excluded.Notes;
            """;
        command.Parameters.AddWithValue("$code", article.Code.Trim());
        command.Parameters.AddWithValue("$familyCode", article.FamilyCode.Trim());
        command.Parameters.AddWithValue("$barcode", article.Barcode.Trim());
        command.Parameters.AddWithValue("$designation", article.Designation.Trim());
        command.Parameters.AddWithValue("$price0", article.Price0);
        command.Parameters.AddWithValue("$price1", article.Price1);
        command.Parameters.AddWithValue("$price2", article.Price2);
        command.Parameters.AddWithValue("$price3", article.Price3);
        command.Parameters.AddWithValue("$price4", article.Price4);
        command.Parameters.AddWithValue("$price5", article.Price5);
        command.Parameters.AddWithValue("$notes", article.Notes);
        command.ExecuteNonQuery();
    }

    public void Delete(string code)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Articles WHERE Code = $code;";
        command.Parameters.AddWithValue("$code", code);
        command.ExecuteNonQuery();
    }
}
