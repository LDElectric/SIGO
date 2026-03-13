namespace SIGO.UI.Resources
{
    /// <summary>
    /// Paleta de cores do sistema - Tons de laranja, laranja claro e branco
    /// </summary>
    public static class ColorPalette
    {
        // Cores Primárias
        public static class Primary
        {
            public static readonly string Orange = "#FF8C00";        // Laranja puro
            public static readonly string DarkOrange = "#E67E22";    // Laranja escuro
            public static readonly string LightOrange = "#FFB84D";   // Laranja claro
            public static readonly string VeryLightOrange = "#FFE6CC"; // Laranja muito claro
        }

        // Cores Neutras
        public static class Neutral
        {
            public static readonly string White = "#FFFFFF";
            public static readonly string LightGray = "#F5F5F5";
            public static readonly string MediumGray = "#CCCCCC";
            public static readonly string DarkGray = "#666666";
            public static readonly string Black = "#000000";
        }

        // Cores de Status
        public static class Status
        {
            public static readonly string Success = "#27AE60";
            public static readonly string Warning = "#F39C12";
            public static readonly string Error = "#E74C3C";
            public static readonly string Info = "#3498DB";
        }

        // Cores de Fundo
        public static class Background
        {
            public static readonly string Main = Primary.VeryLightOrange;
            public static readonly string Secondary = Neutral.LightGray;
            public static readonly string Dark = Neutral.Black;
        }

        // Cores de Texto
        public static class Text
        {
            public static readonly string Primary = Neutral.Black;
            public static readonly string Secondary = Neutral.DarkGray;
            public static readonly string Light = Neutral.White;
            public static readonly string Disabled = Neutral.MediumGray;
        }

        // Cores de Borda
        public static class Border
        {
            public static readonly string Light = Primary.LightOrange;
            public static readonly string Normal = Primary.Orange;
            public static readonly string Dark = Primary.DarkOrange;
        }

        // Cores de Hover/Active
        public static class Interactive
        {
            public static readonly string Hover = Primary.LightOrange;
            public static readonly string Active = Primary.Orange;
            public static readonly string Focus = Primary.DarkOrange;
        }
    }

    /// <summary>
    /// Fontes e estilos tipográficos
    /// </summary>
    public static class Typography
    {
        public const string DefaultFont = "Segoe UI";
        public const string MonospaceFont = "Consolas";

        public static class Sizes
        {
            public const int Small = 11;
            public const int Normal = 12;
            public const int Large = 14;
            public const int ExtraLarge = 16;
            public const int Title = 18;
            public const int HeadingL = 24;
            public const int HeadingXL = 32;
        }

        public static class FontWeights
        {
            public const int Light = 300;
            public const int Normal = 400;
            public const int Medium = 500;
            public const int Bold = 700;
        }
    }

    /// <summary>
    /// Espaçamentos e dimensões
    /// </summary>
    public static class Spacing
    {
        public const int XSmall = 4;
        public const int Small = 8;
        public const int Medium = 12;
        public const int Large = 16;
        public const int XLarge = 24;
        public const int XXLarge = 32;

        // Padding padrão
        public const int PaddingSmall = Small;
        public const int PaddingMedium = Medium;
        public const int PaddingLarge = Large;

        // Margin padrão
        public const int MarginSmall = Small;
        public const int MarginMedium = Medium;
        public const int MarginLarge = Large;
    }

    /// <summary>
    /// Tamanhos de componentes
    /// </summary>
    public static class Sizes
    {
        // Button
        public const int ButtonHeight = 36;
        public const int ButtonHeightSmall = 28;
        public const int ButtonHeightLarge = 44;
        public const int ButtonMinWidth = 80;

        // Input
        public const int InputHeight = 32;
        public const int InputHeightLarge = 40;

        // Header/Footer
        public const int HeaderHeight = 60;
        public const int FooterHeight = 50;

        // Sidebar
        public const int SidebarWidth = 250;

        // Icons
        public const int IconSmall = 16;
        public const int IconMedium = 24;
        public const int IconLarge = 32;

        // Window
        public const int MinWindowWidth = 1024;
        public const int MinWindowHeight = 768;
    }

    /// <summary>
    /// Valores de opacidade
    /// </summary>
    public static class Opacity
    {
        public const double Full = 1.0;
        public const double High = 0.87;
        public const double Medium = 0.60;
        public const double Low = 0.38;
        public const double VeryLow = 0.12;
    }

    /// <summary>
    /// Raios de borda
    /// </summary>
    public static class BorderRadius
    {
        public const int None = 0;
        public const int Small = 4;
        public const int Medium = 6;
        public const int Large = 8;
        public const int XLarge = 12;
        public const int Circle = 50; // Para componentes circulares
    }

    /// <summary>
    /// Sombras
    /// </summary>
    public static class Shadows
    {
        public const string None = "";
        public const string Small = "0 2px 4px rgba(0, 0, 0, 0.1)";
        public const string Medium = "0 4px 8px rgba(0, 0, 0, 0.15)";
        public const string Large = "0 8px 16px rgba(0, 0, 0, 0.2)";
        public const string XLarge = "0 12px 24px rgba(0, 0, 0, 0.25)";
    }
}
