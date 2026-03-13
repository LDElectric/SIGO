using System;
using System.Data.SQLite;
using System.IO;

namespace SIGO.Data
{
    public static class DiagnoseDB
    {
        public static void RunDiagnostics()
        {
            var dbPath = Path.Combine(Directory.GetCurrentDirectory(), "SIGO.db");
            Console.WriteLine($"Database Path: {dbPath}");

            if (!File.Exists(dbPath))
            {
                Console.WriteLine("ERROR: Database file not found!");
                return;
            }

            try
            {
                using (var connection = new SQLiteConnection($"Data Source={dbPath};Version=3;"))
                {
                    connection.Open();
                    Console.WriteLine("Connection opened successfully.");

                    // Check if table exists
                    var checkTableCmd = new SQLiteCommand("SELECT name FROM sqlite_master WHERE type='table' AND name='GeneratorReadings';", connection);
                    var tableName = checkTableCmd.ExecuteScalar() as string;

                    if (string.IsNullOrEmpty(tableName))
                    {
                        Console.WriteLine("ERROR: Table 'GeneratorReadings' does not exist!");
                        return;
                    }
                    Console.WriteLine("Table 'GeneratorReadings' exists.");

                    // Get Schema
                    Console.WriteLine("\n--- Schema ---");
                    var schemaCmd = new SQLiteCommand("PRAGMA table_info(GeneratorReadings);", connection);
                    using (var reader = schemaCmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            Console.WriteLine($"Column: {reader["name"]} ({reader["type"]})");
                        }
                    }

                    // Get Sample Data
                    Console.WriteLine("\n--- Sample Data (First 3 Rows) ---");
                    var dataCmd = new SQLiteCommand("SELECT session_id, generator_number, fluxometro_kg, lavagem_turbina FROM GeneratorReadings ORDER BY id DESC LIMIT 3;", connection);
                    using (var reader = dataCmd.ExecuteReader())
                    {
                        if (!reader.HasRows)
                        {
                            Console.WriteLine("Table is EMPTY.");
                        }
                        while (reader.Read())
                        {
                            var flux = reader["fluxometro_kg"] == DBNull.Value ? "NULL" : reader["fluxometro_kg"].ToString();
                            var lav = reader["lavagem_turbina"] == DBNull.Value ? "NULL" : reader["lavagem_turbina"].ToString();
                            Console.WriteLine($"Session: {reader["session_id"]}, Gen: {reader["generator_number"]}, Flux: {flux}, Lav: {lav}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CRITICAL ERROR: {ex.Message}");
            }
        }
    }
}
