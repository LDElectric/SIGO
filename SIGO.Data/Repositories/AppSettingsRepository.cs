using System;

namespace SIGO.Data.Repositories
{
    public class AppSettingsRepository
    {
        private readonly DatabaseManager _db;

        private const string KeyCompanyLogoPath = "company_logo_path";
        private const string KeyFieldOperators = "field_collection_operators";
        private const string KeyCompanyName = "company_name";
        private const string KeyCompanyPhone = "company_phone";
        private const string KeyCompanyAddress = "company_address";

        public AppSettingsRepository(DatabaseManager db)
        {
            _db = db;
        }

        public string? GetCompanyLogoPath()
        {
            var value = _db.ExecuteScalar("SELECT valor FROM app_settings WHERE chave = @chave", ("@chave", KeyCompanyLogoPath));
            var path = value?.ToString();
            return string.IsNullOrWhiteSpace(path) ? null : path;
        }

        public void SaveCompanyLogoPath(string? logoPath)
        {
            UpsertAppSetting(KeyCompanyLogoPath, logoPath, "Caminho da logomarca da empresa para relatórios");
        }

        public string? GetFieldCollectionOperators()
        {
            return GetStringSetting(KeyFieldOperators);
        }

        public string GetCompanyName()
        {
            return GetStringSetting(KeyCompanyName) ?? string.Empty;
        }

        public string GetCompanyPhone()
        {
            return GetStringSetting(KeyCompanyPhone) ?? string.Empty;
        }

        public string GetCompanyAddress()
        {
            return GetStringSetting(KeyCompanyAddress) ?? string.Empty;
        }

        public void SaveCompanyInfo(string? companyName, string? companyPhone, string? companyAddress)
        {
            UpsertAppSetting(KeyCompanyName, companyName, "Nome da empresa exibido no sistema");
            UpsertAppSetting(KeyCompanyPhone, companyPhone, "Telefone da empresa");
            UpsertAppSetting(KeyCompanyAddress, companyAddress, "Endereco da empresa");
        }

        public void SaveFieldCollectionOperators(string? operatorNames)
        {
            UpsertAppSetting(KeyFieldOperators, operatorNames, "Operadores informados no formulário de coleta de leituras de campo");
        }

        public string? GetStringSetting(string key)
        {
            var value = _db.ExecuteScalar("SELECT valor FROM app_settings WHERE chave = @chave", ("@chave", key));
            var text = value?.ToString();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        public void SaveStringSetting(string key, string? value, string description = "Configuração textual")
        {
            UpsertAppSetting(key, value, description);
        }

        private void UpsertAppSetting(string key, string? value, string description)
        {
            _db.ExecuteCommand(@"
                INSERT INTO app_settings (chave, valor, tipo, descricao, updated_at)
                VALUES (@chave, @valor, 'text', @descricao, @updated)
                ON CONFLICT(chave) DO UPDATE SET
                    valor = excluded.valor,
                    descricao = excluded.descricao,
                    updated_at = excluded.updated_at",
                ("@chave", key),
                ("@valor", value ?? string.Empty),
                ("@descricao", description),
                ("@updated", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
        }
    }
}
