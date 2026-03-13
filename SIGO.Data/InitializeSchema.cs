// InitializeDatabaseSchema.cs
// Minimal program to initialize database schema
using System;
using System.IO;

class Program
{
    static void Main()
    {
        Console.WriteLine("🔧 Initializing database schema...");
        
        var dbPath = Path.Combine("Database", "SIGO.db");
        
        // Check if file exists
        if (!File.Exists(dbPath))
        {
            Console.WriteLine("❌ Error: Database file not found");
            Environment.Exit(1);
        }
        
        try
        {
            // DatabaseManager.Initialize(); will be called by app on first run
            // This file just serves as a reminder to run the app once
            Console.WriteLine("✓ Database file ready");
            Console.WriteLine("");
            Console.WriteLine("Next: Run the RDO application once to initialize schema");
            Console.WriteLine("      The app will automatically create all required tables");
            Console.WriteLine("");
            Console.WriteLine("Location: " + Path.GetFullPath(dbPath));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Error: {ex.Message}");
            Environment.Exit(1);
        }
    }
}
