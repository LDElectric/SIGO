using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SIGO.Core.Models;

namespace SIGO.Data.Repositories
{
    public class CompanyLogoRepository
    {
        private readonly DatabaseManager _databaseManager;

        public CompanyLogoRepository(DatabaseManager databaseManager)
        {
            _databaseManager = databaseManager ?? throw new ArgumentNullException(nameof(databaseManager));
        }

        /// <summary>
        /// Carrega a logo ativa do banco de dados
        /// </summary>
        public byte[]? GetActiveLogo()
        {
            try
            {
                var datatable = _databaseManager.ExecuteQuery(
                    "SELECT logo_data FROM company_logos WHERE is_active = 1 LIMIT 1"
                );

                if (datatable.Rows.Count > 0)
                {
                    return (byte[])datatable.Rows[0]["logo_data"];
                }

                return null;
            }
            catch (Exception ex)
            {
                throw new Exception($"Erro ao carregar logo do banco: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Carrega a logo ativa como string Base64 (para injeção em HTML)
        /// </summary>
        public string? GetActiveLogoAsBase64()
        {
            var logoBytes = GetActiveLogo();
            if (logoBytes == null || logoBytes.Length == 0)
            {
                return null;
            }

            return Convert.ToBase64String(logoBytes);
        }

        /// <summary>
        /// Carrega a logo ativa como Data URI (para <img src="">)
        /// </summary>
        public string? GetActiveLogoAsDataUri()
        {
            try
            {
                var datatable = _databaseManager.ExecuteQuery(
                    "SELECT logo_data, mime_type FROM company_logos WHERE is_active = 1 LIMIT 1"
                );

                if (datatable.Rows.Count == 0)
                {
                    return null;
                }

                var logoBytes = (byte[])datatable.Rows[0]["logo_data"];
                var mimeType = datatable.Rows[0]["mime_type"]?.ToString() ?? "image/png";

                var base64 = Convert.ToBase64String(logoBytes);
                return $"data:{mimeType};base64,{base64}";
            }
            catch (Exception ex)
            {
                throw new Exception($"Erro ao gerar Data URI da logo: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Salva uma nova logo do arquivo do disco
        /// </summary>
        public void SaveLogoFromFile(string filePath)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    throw new FileNotFoundException($"Arquivo não encontrado: {filePath}");
                }

                var fileInfo = new FileInfo(filePath);
                var logoBytes = File.ReadAllBytes(filePath);
                var filename = fileInfo.Name;
                var mimeType = GetMimeType(filePath);
                var fileSize = fileInfo.Length;

                SaveLogo(logoBytes, filename, mimeType, (int)fileSize);
            }
            catch (Exception ex)
            {
                throw new Exception($"Erro ao salvar logo do arquivo: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Salva uma logo diretamente como bytes
        /// </summary>
        public void SaveLogo(byte[] logoData, string filename, string mimeType, int fileSize)
        {
            try
            {
                if (logoData == null || logoData.Length == 0)
                {
                    throw new ArgumentException("Dados da logo não podem estar vazios");
                }

                // Desativa todas as outras logos
                _databaseManager.ExecuteCommand(
                    "UPDATE company_logos SET is_active = 0"
                );

                // Verifica se já existe logo
                var existing = _databaseManager.ExecuteQuery(
                    "SELECT id FROM company_logos WHERE filename = @filename",
                    ("@filename", (object)filename)
                );

                if (existing.Rows.Count > 0)
                {
                    // Atualiza logo existente
                    _databaseManager.ExecuteCommand(
                        @"UPDATE company_logos 
                          SET logo_data = @data, 
                              mime_type = @mime, 
                              file_size = @size, 
                              is_active = 1,
                              updated_at = CURRENT_TIMESTAMP 
                          WHERE filename = @filename",
                        ("@data", (object)logoData),
                        ("@mime", (object)mimeType),
                        ("@size", (object)fileSize),
                        ("@filename", (object)filename)
                    );
                }
                else
                {
                    // Insere nova logo
                    _databaseManager.ExecuteCommand(
                        @"INSERT INTO company_logos (logo_data, filename, mime_type, file_size, is_active) 
                          VALUES (@data, @filename, @mime, @size, 1)",
                        ("@data", (object)logoData),
                        ("@filename", (object)filename),
                        ("@mime", (object)mimeType),
                        ("@size", (object)fileSize)
                    );
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Erro ao salvar logo: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Obtém informações da logo ativa
        /// </summary>
        public LogoInfo? GetActiveLogoInfo()
        {
            try
            {
                var datatable = _databaseManager.ExecuteQuery(
                    @"SELECT id, filename, mime_type, file_size, created_at, updated_at 
                      FROM company_logos WHERE is_active = 1 LIMIT 1"
                );

                if (datatable.Rows.Count == 0)
                {
                    return null;
                }

                var row = datatable.Rows[0];
                return new LogoInfo
                {
                    Id = Convert.ToInt32(row["id"]),
                    Filename = row["filename"]?.ToString() ?? string.Empty,
                    MimeType = row["mime_type"]?.ToString() ?? "image/png",
                    FileSize = Convert.ToInt32(row["file_size"] ?? 0),
                    CreatedAt = row["created_at"] != DBNull.Value ? Convert.ToDateTime(row["created_at"]) : DateTime.Now,
                    UpdatedAt = row["updated_at"] != DBNull.Value ? Convert.ToDateTime(row["updated_at"]) : DateTime.Now
                };
            }
            catch (Exception ex)
            {
                throw new Exception($"Erro ao obter informações da logo: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Obtém o timestamp da última atualização (para cache validation)
        /// </summary>
        public DateTime? GetActiveLogoTimestamp()
        {
            var info = GetActiveLogoInfo();
            return info?.UpdatedAt;
        }

        /// <summary>
        /// Verifica se existe uma logo ativa
        /// </summary>
        public bool HasActiveLogo()
        {
            try
            {
                var datatable = _databaseManager.ExecuteQuery(
                    "SELECT COUNT(*) as count FROM company_logos WHERE is_active = 1"
                );

                if (datatable.Rows.Count > 0)
                {
                    return Convert.ToInt32(datatable.Rows[0]["count"]) > 0;
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Lista todas as logos armazenadas
        /// </summary>
        public List<LogoInfo> GetAllLogos()
        {
            try
            {
                var datatable = _databaseManager.ExecuteQuery(
                    @"SELECT id, filename, mime_type, file_size, is_active, created_at, updated_at 
                      FROM company_logos 
                      ORDER BY updated_at DESC"
                );

                var logos = new List<LogoInfo>();
                foreach (System.Data.DataRow row in datatable.Rows)
                {
                    logos.Add(new LogoInfo
                    {
                        Id = Convert.ToInt32(row["id"]),
                        Filename = row["filename"]?.ToString() ?? string.Empty,
                        MimeType = row["mime_type"]?.ToString() ?? "image/png",
                        FileSize = Convert.ToInt32(row["file_size"] ?? 0),
                        IsActive = Convert.ToBoolean(row["is_active"] ?? false),
                        CreatedAt = row["created_at"] != DBNull.Value ? Convert.ToDateTime(row["created_at"]) : DateTime.Now,
                        UpdatedAt = row["updated_at"] != DBNull.Value ? Convert.ToDateTime(row["updated_at"]) : DateTime.Now
                    });
                }

                return logos;
            }
            catch (Exception ex)
            {
                throw new Exception($"Erro ao listar logos: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Deleta uma logo pelo ID
        /// </summary>
        public void DeleteLogo(int logoId)
        {
            try
            {
                _databaseManager.ExecuteCommand(
                    "DELETE FROM company_logos WHERE id = @id",
                    ("@id", (object)logoId)
                );
            }
            catch (Exception ex)
            {
                throw new Exception($"Erro ao deletar logo: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Define uma logo como ativa pelo ID
        /// </summary>
        public void SetActiveLogoById(int logoId)
        {
            try
            {
                // Verifica se logo existe
                var datatable = _databaseManager.ExecuteQuery(
                    "SELECT id FROM company_logos WHERE id = @id",
                    ("@id", (object)logoId)
                );

                if (datatable.Rows.Count == 0)
                {
                    throw new Exception($"Logo com ID {logoId} não encontrada");
                }

                // Desativa todas
                _databaseManager.ExecuteCommand("UPDATE company_logos SET is_active = 0");

                // Ativa a selecionada
                _databaseManager.ExecuteCommand(
                    "UPDATE company_logos SET is_active = 1, updated_at = CURRENT_TIMESTAMP WHERE id = @id",
                    ("@id", (object)logoId)
                );
            }
            catch (Exception ex)
            {
                throw new Exception($"Erro ao ativar logo: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Obtém o tipo MIME baseado na extensão do arquivo
        /// </summary>
        private string GetMimeType(string filePath)
        {
            var extension = Path.GetExtension(filePath).ToLower();
            
            return extension switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".svg" => "image/svg+xml",
                ".webp" => "image/webp",
                ".bmp" => "image/bmp",
                _ => "image/png" // padrão
            };
        }
    }

    /// <summary>
    /// DTO com informações da logo
    /// </summary>
    public class LogoInfo
    {
        public int Id { get; set; }
        public string Filename { get; set; } = string.Empty;
        public string MimeType { get; set; } = "image/png";
        public int FileSize { get; set; }
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
