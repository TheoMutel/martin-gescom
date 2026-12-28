using GestionMsDos.Domain;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Data.Sqlite;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GestionMsDos.Data;

public sealed class ArticleCsvImporter
{
    private static readonly string[] ExpectedHeaders =
    [
        "COD_PROD", "LIB_PROD", "COD_FOU", "REF_FOU", "FAM_ART", "S_FAM_ART",
        "DIVISIB", "STOCK_INIT", "STOCK_MINI", "STOCK_MAXI", "TOTAL_ENTR",
        "DATE_ENTRE", "DERNIER_PA", "P_U_S_I", "TOTAL_SORT", "DATE_SORTI",
        "DERNIER_PV", "P_V_MOYEN", "C_A_ACHAT", "C_A_VENTE", "COMMENT_1",
        "COMMENT_2", "P_V_1", "P_V_2", "P_V_3", "P_V_4", "P_V_5", "P_V_6",
        "EMBALLAGE", "COD_FOU_1", "COD_FOU_2", "COD_FOU_3", "COD_FOU_4",
        "COD_FOU_5", "COD_FOU_6", "COD_FOU_7", "COD_FOU_8", "COD_FOU_9",
        "COD_FOU_0"
    ];

    public int Import(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Le fichier CSV à importer est introuvable.", filePath);
        }

        var records = ReadRecords(filePath);
        Database.Initialize();

        using var connection = Database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var articleCommand = connection.CreateCommand();
        articleCommand.Transaction = transaction;
        articleCommand.CommandText = """
            INSERT INTO Articles
                (Code, FamilyCode, AlphaCode, Barcode, Designation,
                 Price0, Price1, Price2, Price3, Price4, Price5)
            VALUES
                ($code, $familyCode, $familyCode, '', $designation,
                 $price0, $price1, $price2, $price3, $price4, $price5)
            ON CONFLICT(Code) DO UPDATE SET
                FamilyCode = excluded.FamilyCode,
                AlphaCode = excluded.AlphaCode,
                Designation = excluded.Designation,
                Price0 = excluded.Price0,
                Price1 = excluded.Price1,
                Price2 = excluded.Price2,
                Price3 = excluded.Price3,
                Price4 = excluded.Price4,
                Price5 = excluded.Price5;
            """;
        var codeParameter = articleCommand.Parameters.Add("$code", SqliteType.Text);
        var familyParameter = articleCommand.Parameters.Add("$familyCode", SqliteType.Text);
        var designationParameter = articleCommand.Parameters.Add("$designation", SqliteType.Text);
        var priceParameters = Enumerable.Range(0, 6)
            .Select(index => articleCommand.Parameters.Add($"$price{index}", SqliteType.Real))
            .ToArray();

        using var sourceCommand = connection.CreateCommand();
        sourceCommand.Transaction = transaction;
        sourceCommand.CommandText = """
            INSERT INTO ArticleSourceData (ArticleCode, SourceFile, SourceRowNumber, DataJson)
            VALUES ($code, $sourceFile, $rowNumber, $dataJson)
            ON CONFLICT(ArticleCode) DO UPDATE SET
                SourceFile = excluded.SourceFile,
                SourceRowNumber = excluded.SourceRowNumber,
                DataJson = excluded.DataJson,
                ImportedAt = strftime('%Y-%m-%dT%H:%M:%fZ', 'now');
            """;
        var sourceCodeParameter = sourceCommand.Parameters.Add("$code", SqliteType.Text);
        var sourceFileParameter = sourceCommand.Parameters.Add("$sourceFile", SqliteType.Text);
        var rowNumberParameter = sourceCommand.Parameters.Add("$rowNumber", SqliteType.Integer);
        var dataJsonParameter = sourceCommand.Parameters.Add("$dataJson", SqliteType.Text);

        foreach (var record in records)
        {
            codeParameter.Value = record.Article.Code;
            familyParameter.Value = record.Article.FamilyCode;
            designationParameter.Value = record.Article.Designation;
            var prices = new[]
            {
                record.Article.Price0, record.Article.Price1, record.Article.Price2,
                record.Article.Price3, record.Article.Price4, record.Article.Price5
            };
            for (var index = 0; index < prices.Length; index++)
            {
                priceParameters[index].Value = prices[index];
            }
            articleCommand.ExecuteNonQuery();

            sourceCodeParameter.Value = record.Article.Code;
            sourceFileParameter.Value = Path.GetFileName(filePath);
            rowNumberParameter.Value = record.RowNumber;
            dataJsonParameter.Value = JsonSerializer.Serialize(record.SourceData);
            sourceCommand.ExecuteNonQuery();
        }

        transaction.Commit();
        return records.Count;
    }

    private static List<ImportRecord> ReadRecords(string filePath)
    {
        using var parser = new TextFieldParser(filePath, Encoding.UTF8, detectEncoding: true)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(",");

        var headers = parser.ReadFields()
            ?? throw new InvalidDataException("Le fichier CSV ne contient pas d'en-tête.");
        if (!headers.SequenceEqual(ExpectedHeaders, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "Les colonnes du fichier ne correspondent pas au format d'articles attendu.");
        }

        var records = new List<ImportRecord>();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rowNumber = 1;
        while (!parser.EndOfData)
        {
            rowNumber++;
            var fields = parser.ReadFields()
                ?? throw new InvalidDataException($"La ligne {rowNumber} du CSV est vide ou invalide.");
            if (fields.Length != ExpectedHeaders.Length)
            {
                throw new InvalidDataException(
                    $"La ligne {rowNumber} contient {fields.Length} colonnes au lieu de {ExpectedHeaders.Length}.");
            }

            var sourceData = new Dictionary<string, string>(ExpectedHeaders.Length, StringComparer.Ordinal);
            for (var index = 0; index < ExpectedHeaders.Length; index++)
            {
                sourceData.Add(ExpectedHeaders[index], fields[index] ?? string.Empty);
            }

            var code = RequiredValue(sourceData, "COD_PROD", rowNumber);
            var designation = RequiredValue(sourceData, "LIB_PROD", rowNumber);
            var familyCode = RequiredValue(sourceData, "FAM_ART", rowNumber);
            if (code.Length > 20 || designation.Length > 200 || familyCode.Length > 30)
            {
                throw new InvalidDataException(
                    $"Les données de l'article à la ligne {rowNumber} dépassent les limites autorisées.");
            }
            if (!codes.Add(code))
            {
                throw new InvalidDataException($"Le code article « {code} » apparaît plusieurs fois dans le CSV.");
            }

            records.Add(new ImportRecord(
                new Article
                {
                    Code = code,
                    FamilyCode = familyCode,
                    Designation = designation,
                    Price0 = ReadPrice(sourceData, "P_V_1", rowNumber),
                    Price1 = ReadPrice(sourceData, "P_V_2", rowNumber),
                    Price2 = ReadPrice(sourceData, "P_V_3", rowNumber),
                    Price3 = ReadPrice(sourceData, "P_V_4", rowNumber),
                    Price4 = ReadPrice(sourceData, "P_V_5", rowNumber),
                    Price5 = ReadPrice(sourceData, "P_V_6", rowNumber)
                },
                sourceData,
                rowNumber));
        }

        if (records.Count == 0)
        {
            throw new InvalidDataException("Le fichier CSV ne contient aucun article.");
        }

        return records;
    }

    private static string RequiredValue(
        IReadOnlyDictionary<string, string> sourceData,
        string column,
        int rowNumber)
    {
        var value = sourceData[column].Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException(
                $"La colonne {column} est vide à la ligne {rowNumber}.");
        }
        return value;
    }

    private static decimal ReadPrice(
        IReadOnlyDictionary<string, string> sourceData,
        string column,
        int rowNumber)
    {
        var value = sourceData[column].Trim();
        if (string.IsNullOrEmpty(value))
        {
            return 0;
        }

        if (decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var price)
            && price >= 0)
        {
            return price;
        }

        throw new InvalidDataException(
            $"Le tarif {column} de la ligne {rowNumber} n'est pas un montant valide.");
    }

    private sealed record ImportRecord(Article Article, Dictionary<string, string> SourceData, int RowNumber);
}
