using GestionMsDos.Data;

if (args.Length == 1 && args[0] == "--verify")
{
    Database.Initialize();
    using var connection = Database.OpenConnection();
    var articles = ReadCount("SELECT COUNT(*) FROM Articles;");
    var sourceRows = ReadCount("SELECT COUNT(*) FROM ArticleSourceData;");
    var vatSettings = ReadCount("SELECT COUNT(*) FROM VatRateSettings;");
    var outputSettings = ReadCount("SELECT COUNT(*) FROM DocumentOutputSettings;");
    using var foreignKeyCommand = connection.CreateCommand();
    foreignKeyCommand.CommandText = "PRAGMA foreign_key_check;";
    using var violations = foreignKeyCommand.ExecuteReader();
    var hasForeignKeyViolations = violations.Read();

    using var dataCommand = connection.CreateCommand();
    dataCommand.CommandText = """
        SELECT DataJson, Price0, Price1, Price2, Price3, Price4, Price5
        FROM ArticleSourceData
        JOIN Articles ON Articles.Code = ArticleSourceData.ArticleCode;
        """;
    using var dataReader = dataCommand.ExecuteReader();
    var incompleteSourceRows = 0;
    while (dataReader.Read())
    {
        using var sourceData = System.Text.Json.JsonDocument.Parse(dataReader.GetString(0));
        if (sourceData.RootElement.EnumerateObject().Count() != 39)
        {
            incompleteSourceRows++;
            continue;
        }

        for (var index = 0; index < 6; index++)
        {
            var sourcePrice = sourceData.RootElement.GetProperty($"P_V_{index + 1}").GetString();
            var expectedPrice = string.IsNullOrWhiteSpace(sourcePrice)
                ? 0
                : decimal.Parse(sourcePrice, System.Globalization.CultureInfo.InvariantCulture);
            if (Convert.ToDecimal(dataReader.GetValue(index + 1),
                    System.Globalization.CultureInfo.InvariantCulture) != expectedPrice)
            {
                incompleteSourceRows++;
                break;
            }
        }
    }

    Console.WriteLine(
        $"Articles : {articles}; données CSV conservées : {sourceRows}; lignes complètes/tarifs conformes : {sourceRows - incompleteSourceRows}; TVA : {vatSettings}; réglages PDF : {outputSettings}; violations de clés étrangères : {(hasForeignKeyViolations ? "oui" : "non")}.");
    return hasForeignKeyViolations || sourceRows > articles || incompleteSourceRows > 0 ? 1 : 0;

    int ReadCount(string query)
    {
        using var command = connection.CreateCommand();
        command.CommandText = query;
        return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }
}

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage : ArticleCsvImport <fichier.csv> | --verify");
    return 2;
}

try
{
    var count = new ArticleCsvImporter().Import(args[0]);
    Console.WriteLine($"{count} articles importés.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Échec de l'import : {ex.Message}");
    return 1;
}
