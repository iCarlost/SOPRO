using System.Drawing;

namespace SOPRO.WinForms.Helpers
{
    /// <summary>
    /// Presets de tema seleccionables por el usuario (issue #203). El tema es
    /// FIJO durante toda la vida del proceso: se resuelve una vez en el arranque
    /// y no se cambia en caliente.
    /// </summary>
    internal enum SoproTemaPreset
    {
        /// <summary>Azul SOPRO histórico. Es la paleta por omisión y la referencia exacta de regresión.</summary>
        ClaroAzul,

        /// <summary>Grafito claro: preset neutral claro con acentos de azul profundo (issues #209 y #213).</summary>
        Grafito,

        /// <summary>Claro con acentos verde/teal.</summary>
        ClaroVerde,
    }

    /// <summary>
    /// Paleta inmutable de un preset: TODOS los tokens del tema resueltos para
    /// ese preset, incluidos los roles semánticos de primer plano
    /// (<see cref="OnBrand"/>, <see cref="OnHeader"/>, <see cref="OnSelection"/>),
    /// que existen porque <see cref="Surface"/> no puede servir a la vez de
    /// fondo y de texto sobre acentos.
    ///
    /// Objeto de valor: se construye una sola vez por preset y nunca se muta.
    /// Las paletas viven en <see cref="SoproTheme"/>; ningún diálogo debe
    /// modificarlas.
    /// </summary>
    internal sealed record SoproTemaPaleta
    {
        // --- Identidad estable ---

        public required SoproTemaPreset Preset { get; init; }

        /// <summary>ID estable para persistencia (nunca se traduce ni se renombra).</summary>
        public required string Id { get; init; }

        /// <summary>Nombre visible en español para selectores y diálogos.</summary>
        public required string Nombre { get; init; }

        // --- Marca ---

        public required Color Brand { get; init; }
        public required Color BrandMd { get; init; }
        public required Color BrandLt { get; init; }

        /// <summary>Relleno de hover de la acción primaria (con <see cref="OnBrand"/> encima).</summary>
        public required Color BrandHover { get; init; }

        // --- Texto ---

        public required Color Ink { get; init; }
        public required Color Ink2 { get; init; }
        public required Color Muted { get; init; }

        // --- Fondos ---

        public required Color BgBase { get; init; }
        public required Color BgTint2 { get; init; }

        // --- Superficies ---

        public required Color Surface { get; init; }
        public required Color SurfaceBorder { get; init; }

        // --- Rejilla ---

        public required Color RowAlt { get; init; }
        public required Color GridLine { get; init; }
        public required Color SelBg { get; init; }

        /// <summary>Primer plano legible sobre <see cref="SelBg"/>.</summary>
        public required Color OnSelection { get; init; }

        // --- Chrome histórico (header oscuro, sidebar, ribbon) ---

        public required Color SidebarBg { get; init; }
        public required Color SidebarHeaderBg { get; init; }
        public required Color RibbonSeparator { get; init; }
        public required Color Disabled { get; init; }

        public required Color HeaderDark { get; init; }
        public required Color HeaderBottom { get; init; }
        public required Color RibbonText { get; init; }
        public required Color RibbonHover { get; init; }
        public required Color RibbonActive { get; init; }

        /// <summary>Hover del comando ACTIVO: relleno con <see cref="OnBrand"/> encima.</summary>
        public required Color RibbonActiveHover { get; init; }

        public required Color RibbonDown { get; init; }

        /// <summary>Presionado del comando ACTIVO (paso más profundo que <see cref="RibbonActive"/>).</summary>
        public required Color RibbonActivePressed { get; init; }

        public required Color RibbonDisabledIcon { get; init; }
        public required Color RibbonSeparatorDark { get; init; }
        public required Color SidebarBg2 { get; init; }
        public required Color SidebarHeaderBg2 { get; init; }
        public required Color SidebarHairline { get; init; }
        public required Color SidebarText { get; init; }
        public required Color SidebarTextGroup { get; init; }
        public required Color SidebarActive { get; init; }

        // --- Derivados del encabezado y las tarjetas ---

        public required Color SubtitleText { get; init; }
        public required Color HeaderBg { get; init; }
        public required Color CenterBg { get; init; }
        public required Color SecondaryBg { get; init; }
        public required Color SecondaryHoverBg { get; init; }
        public required Color GlyphIdle { get; init; }
        public required Color HoverBg { get; init; }
        public required Color Glow { get; init; }

        // --- Roles semánticos de primer plano ---

        /// <summary>Primer plano sobre rellenos de marca (<see cref="RibbonActive"/>, <see cref="RibbonActiveHover"/>, <see cref="BrandHover"/>, <see cref="RibbonDown"/>).</summary>
        public required Color OnBrand { get; init; }

        /// <summary>Primer plano sobre la banda de encabezado de diálogo (<see cref="HeaderDark"/>).</summary>
        public required Color OnHeader { get; init; }

        /// <summary>
        /// Color semántico de error (texto y glifos): SIEMPRE legible sobre las
        /// superficies de diálogo de su propia paleta (≥4.5:1 sobre
        /// <see cref="Surface"/> y <see cref="CenterBg"/>).
        /// </summary>
        public required Color Error { get; init; }

        /// <summary>
        /// Tinte de presionado del ribbon claro: fondo de los estados presionados
        /// de la banda de comandos, siempre legible con <see cref="Ink2"/>.
        /// </summary>
        public required Color RibbonPressed { get; init; }

        // --- Acentos de dato (Indirectos, issue #213) ---

        /// <summary>
        /// Acento semántico de DATO: rótulo "% Oficina Central" del resumen de
        /// Indirectos, sobre la tarjeta de resumen (<see cref="Surface"/>).
        /// El valor por omisión reproduce el color histórico que estaba
        /// codificado en el Designer, de modo que los presets que no lo
        /// redefinen se ven EXACTAMENTE igual que antes.
        /// </summary>
        public Color AcentoInfo { get; init; } = Color.FromArgb(0x21, 0x96, 0xF3);

        /// <summary>Acento semántico de DATO: rótulo "% Campo" de Indirectos.</summary>
        public Color AcentoAviso { get; init; } = Color.FromArgb(0xFF, 0x98, 0x00);

        /// <summary>Acento semántico de DATO: rótulo "% TOTAL INDIRECTOS" de Indirectos.</summary>
        public Color AcentoExito { get; init; } = Color.FromArgb(0x4C, 0xAF, 0x50);

        // --- Vista previa (selectores de tema) ---

        public Color PreviewFondo => Surface;
        public Color PreviewAcento => RibbonActive;
        public Color PreviewTinta => Ink;
        public Color PreviewBorde => SurfaceBorder;

        // =====================================================================
        // Paletas
        // =====================================================================

        /// <summary>
        /// Azul histórico: replica EXACTAMENTE los tokens vigentes (incluidos los
        /// valores que antes estaban codificados en el ribbon claro).
        /// </summary>
        internal static readonly SoproTemaPaleta ClaroAzul = new()
        {
            Preset = SoproTemaPreset.ClaroAzul,
            Id = "claro-azul",
            Nombre = "Azul claro",

            Brand = Color.FromArgb(0x1E, 0x40, 0xAF),
            BrandMd = Color.FromArgb(0x1D, 0x4E, 0xD8),
            BrandLt = Color.FromArgb(0x3B, 0x82, 0xF6),
            BrandHover = Color.FromArgb(0x1E, 0x40, 0xAF),

            Ink = Color.FromArgb(0x0A, 0x0F, 0x1E),
            Ink2 = Color.FromArgb(0x1E, 0x29, 0x3B),
            Muted = Color.FromArgb(0x4B, 0x5A, 0x72),

            BgBase = Color.FromArgb(0xDB, 0xEA, 0xFE),
            BgTint2 = Color.FromArgb(0xE0, 0xE7, 0xFF),

            Surface = Color.FromArgb(0xFF, 0xFF, 0xFF),
            SurfaceBorder = Color.FromArgb(0xC7, 0xD7, 0xF0),

            RowAlt = Color.FromArgb(0xF8, 0xFA, 0xFC),
            GridLine = Color.FromArgb(0xE2, 0xE8, 0xF0),
            SelBg = Color.FromArgb(0xDB, 0xEA, 0xFE),
            OnSelection = Color.FromArgb(0x0A, 0x0F, 0x1E),

            SidebarBg = Color.FromArgb(0xFA, 0xFA, 0xFA),
            SidebarHeaderBg = Color.FromArgb(0xF0, 0xF0, 0xF3),
            RibbonSeparator = Color.FromArgb(0xC8, 0xC8, 0xC8),
            Disabled = Color.FromArgb(0x78, 0x78, 0x78),

            HeaderDark = Color.FromArgb(0x1E, 0x29, 0x3B),
            HeaderBottom = Color.FromArgb(0x0F, 0x17, 0x2A),
            RibbonText = Color.FromArgb(0xE2, 0xE8, 0xF0),
            RibbonHover = Color.FromArgb(0x33, 0x41, 0x55),
            RibbonActive = Color.FromArgb(0x1D, 0x4E, 0xD8),
            RibbonActiveHover = Color.FromArgb(0x1E, 0x40, 0xAF),
            RibbonDown = Color.FromArgb(0x0F, 0x17, 0x2A),
            RibbonActivePressed = Color.FromArgb(0x1E, 0x3A, 0x8A),
            RibbonDisabledIcon = Color.FromArgb(0x94, 0xA3, 0xB8),
            RibbonSeparatorDark = Color.FromArgb(0x47, 0x55, 0x69),
            SidebarBg2 = Color.FromArgb(0xF1, 0xF5, 0xF9),
            SidebarHeaderBg2 = Color.FromArgb(0xE2, 0xE8, 0xF0),
            SidebarHairline = Color.FromArgb(0xCB, 0xD5, 0xE1),
            SidebarText = Color.FromArgb(0x33, 0x41, 0x55),
            SidebarTextGroup = Color.FromArgb(0x0F, 0x17, 0x2A),
            SidebarActive = Color.FromArgb(0xDB, 0xEA, 0xFE),

            SubtitleText = Color.FromArgb(0xCB, 0xD5, 0xE1),
            HeaderBg = Color.FromArgb(0xF1, 0xF5, 0xF9),
            CenterBg = Color.FromArgb(0xF8, 0xFA, 0xFC),
            SecondaryBg = Color.FromArgb(0xF1, 0xF5, 0xF9),
            SecondaryHoverBg = Color.FromArgb(0xE2, 0xE8, 0xF0),
            GlyphIdle = Color.FromArgb(0x8A, 0x94, 0xA6),
            HoverBg = Color.FromArgb(0xEA, 0xF2, 0xFF),
            Glow = Color.FromArgb(0x18, 0x0F, 0x17, 0x2A),

            OnBrand = Color.FromArgb(0xFF, 0xFF, 0xFF),
            OnHeader = Color.FromArgb(0xFF, 0xFF, 0xFF),
            Error = Color.FromArgb(0xB4, 0x23, 0x18),
            RibbonPressed = Color.FromArgb(0xDB, 0xEA, 0xFE),
        };

        /// <summary>
        /// Grafito claro (issue #213): preset neutral claro. Superficie blanca
        /// (las hojas de datos y los campos de edición son blancos por
        /// contrato), fondos y chrome en piedra neutra muy sutil, y banda de
        /// encabezado/ribbon en grafito oscuro neutro con el mismo acento de
        /// marca azul que rediseña #209, oscurecido para conservar el
        /// contraste sobre el blanco (borde de celda activa ≥3:1). Los roles
        /// semánticos de primer plano se adaptan a las superficies claras
        /// (OnBrand blanco sobre grafito, OnSelection oscuro sobre SelBg claro,
        /// Error del tema claro) y los acentos de dato de Indirectos se
        /// oscurecen SOLO en este preset (aprobado por el usuario) para dar
        /// ≥3:1 sobre el blanco.
        /// </summary>
        internal static readonly SoproTemaPaleta Grafito = new()
        {
            Preset = SoproTemaPreset.Grafito,
            Id = "grafito",
            Nombre = "Grafito claro",

            Brand = Color.FromArgb(0x1E, 0x40, 0xAF),
            BrandMd = Color.FromArgb(0x2C, 0x5B, 0xC4),
            BrandLt = Color.FromArgb(0x44, 0x79, 0xE0),
            BrandHover = Color.FromArgb(0x1E, 0x3A, 0x8A),

            Ink = Color.FromArgb(0x1A, 0x1D, 0x21),
            Ink2 = Color.FromArgb(0x3A, 0x3F, 0x45),
            Muted = Color.FromArgb(0x56, 0x5E, 0x67),

            BgBase = Color.FromArgb(0xEC, 0xEE, 0xF0),
            BgTint2 = Color.FromArgb(0xF0, 0xF2, 0xF3),

            Surface = Color.FromArgb(0xFF, 0xFF, 0xFF),
            SurfaceBorder = Color.FromArgb(0xD5, 0xD9, 0xDE),

            RowAlt = Color.FromArgb(0xF4, 0xF6, 0xF7),
            GridLine = Color.FromArgb(0xE3, 0xE6, 0xE9),
            SelBg = Color.FromArgb(0xD3, 0xDC, 0xE3),
            OnSelection = Color.FromArgb(0x0B, 0x12, 0x20),

            SidebarBg = Color.FromArgb(0xFA, 0xFA, 0xFB),
            SidebarHeaderBg = Color.FromArgb(0xF0, 0xF1, 0xF3),
            RibbonSeparator = Color.FromArgb(0xC9, 0xCE, 0xD4),
            Disabled = Color.FromArgb(0x76, 0x7D, 0x85),

            HeaderDark = Color.FromArgb(0x22, 0x27, 0x2E),
            HeaderBottom = Color.FromArgb(0x17, 0x1C, 0x22),
            RibbonText = Color.FromArgb(0xE2, 0xE8, 0xF0),
            RibbonHover = Color.FromArgb(0x33, 0x3A, 0x43),
            RibbonActive = Color.FromArgb(0x2F, 0x35, 0x3D),
            RibbonActiveHover = Color.FromArgb(0x27, 0x2C, 0x33),
            RibbonDown = Color.FromArgb(0x1F, 0x24, 0x2A),
            RibbonActivePressed = Color.FromArgb(0x19, 0x1E, 0x24),
            RibbonDisabledIcon = Color.FromArgb(0x7C, 0x87, 0x94),
            RibbonSeparatorDark = Color.FromArgb(0x3A, 0x41, 0x49),
            SidebarBg2 = Color.FromArgb(0xF0, 0xF2, 0xF3),
            SidebarHeaderBg2 = Color.FromArgb(0xEC, 0xEE, 0xF0),
            SidebarHairline = Color.FromArgb(0xDD, 0xE0, 0xE4),
            SidebarText = Color.FromArgb(0x3A, 0x3F, 0x45),
            SidebarTextGroup = Color.FromArgb(0x1A, 0x1D, 0x21),
            SidebarActive = Color.FromArgb(0xE4, 0xE8, 0xEC),

            SubtitleText = Color.FromArgb(0xB9, 0xC1, 0xCA),
            HeaderBg = Color.FromArgb(0xEF, 0xF1, 0xF2),
            CenterBg = Color.FromArgb(0xF5, 0xF6, 0xF7),
            SecondaryBg = Color.FromArgb(0xED, 0xEF, 0xF1),
            SecondaryHoverBg = Color.FromArgb(0xE2, 0xE5, 0xE8),
            GlyphIdle = Color.FromArgb(0x8A, 0x92, 0x9C),
            HoverBg = Color.FromArgb(0xE8, 0xEB, 0xEE),
            Glow = Color.FromArgb(0x1E, 0x00, 0x00, 0x00),

            OnBrand = Color.FromArgb(0xFF, 0xFF, 0xFF),
            OnHeader = Color.FromArgb(0xF8, 0xFA, 0xFC),
            Error = Color.FromArgb(0xB4, 0x23, 0x18),
            RibbonPressed = Color.FromArgb(0xDF, 0xE3, 0xE7),

            AcentoInfo = Color.FromArgb(0x1D, 0x4E, 0xD8),
            AcentoAviso = Color.FromArgb(0xC2, 0x41, 0x0C),
            AcentoExito = Color.FromArgb(0x15, 0x80, 0x3D),
        };

        /// <summary>
        /// Claro con acentos verde/teal: superficies claras con tinte verde muy
        /// suave, encabezados y acciones en verde profundo.
        /// </summary>
        internal static readonly SoproTemaPaleta ClaroVerde = new()
        {
            Preset = SoproTemaPreset.ClaroVerde,
            Id = "claro-verde",
            Nombre = "Verde claro",

            Brand = Color.FromArgb(0x0F, 0x6B, 0x4F),
            BrandMd = Color.FromArgb(0x12, 0x80, 0x5F),
            BrandLt = Color.FromArgb(0x2E, 0x9E, 0x7A),
            BrandHover = Color.FromArgb(0x0B, 0x6B, 0x4F),

            Ink = Color.FromArgb(0x07, 0x1B, 0x14),
            Ink2 = Color.FromArgb(0x1D, 0x3A, 0x2F),
            Muted = Color.FromArgb(0x46, 0x69, 0x5B),

            BgBase = Color.FromArgb(0xDD, 0xF3, 0xE9),
            BgTint2 = Color.FromArgb(0xE7, 0xF7, 0xEF),

            Surface = Color.FromArgb(0xFF, 0xFF, 0xFF),
            SurfaceBorder = Color.FromArgb(0xC7, 0xE2, 0xD5),

            RowAlt = Color.FromArgb(0xF5, 0xFA, 0xF7),
            GridLine = Color.FromArgb(0xDC, 0xEB, 0xE4),
            SelBg = Color.FromArgb(0xCF, 0xEB, 0xDE),
            OnSelection = Color.FromArgb(0x07, 0x1B, 0x14),

            SidebarBg = Color.FromArgb(0xFA, 0xFC, 0xFB),
            SidebarHeaderBg = Color.FromArgb(0xF0, 0xF6, 0xF3),
            RibbonSeparator = Color.FromArgb(0xC8, 0xD8, 0xD0),
            Disabled = Color.FromArgb(0x6B, 0x7F, 0x76),

            HeaderDark = Color.FromArgb(0x13, 0x31, 0x29),
            HeaderBottom = Color.FromArgb(0x0A, 0x21, 0x1B),
            RibbonText = Color.FromArgb(0xE6, 0xF2, 0xEC),
            RibbonHover = Color.FromArgb(0x2F, 0x4A, 0x3F),
            RibbonActive = Color.FromArgb(0x0E, 0x7A, 0x57),
            RibbonActiveHover = Color.FromArgb(0x0B, 0x6B, 0x4F),
            RibbonDown = Color.FromArgb(0x0A, 0x5C, 0x42),
            RibbonActivePressed = Color.FromArgb(0x08, 0x4A, 0x36),
            RibbonDisabledIcon = Color.FromArgb(0x6E, 0x8A, 0x80),
            RibbonSeparatorDark = Color.FromArgb(0x47, 0x63, 0x5A),
            SidebarBg2 = Color.FromArgb(0xF0, 0xF7, 0xF3),
            SidebarHeaderBg2 = Color.FromArgb(0xE1, 0xEF, 0xE7),
            SidebarHairline = Color.FromArgb(0xD5, 0xE7, 0xDE),
            SidebarText = Color.FromArgb(0x2C, 0x4A, 0x3E),
            SidebarTextGroup = Color.FromArgb(0x0B, 0x2A, 0x20),
            SidebarActive = Color.FromArgb(0xCF, 0xEB, 0xDE),

            SubtitleText = Color.FromArgb(0xB7, 0xD2, 0xC6),
            HeaderBg = Color.FromArgb(0xF0, 0xF7, 0xF3),
            CenterBg = Color.FromArgb(0xF8, 0xFC, 0xFA),
            SecondaryBg = Color.FromArgb(0xF0, 0xF7, 0xF3),
            SecondaryHoverBg = Color.FromArgb(0xE1, 0xEF, 0xE7),
            GlyphIdle = Color.FromArgb(0x8A, 0x9A, 0x93),
            HoverBg = Color.FromArgb(0xE9, 0xF6, 0xEF),
            Glow = Color.FromArgb(0x18, 0x13, 0x31, 0x29),

            OnBrand = Color.FromArgb(0xFF, 0xFF, 0xFF),
            OnHeader = Color.FromArgb(0xF8, 0xFA, 0xFC),
            Error = Color.FromArgb(0xB4, 0x23, 0x18),
            RibbonPressed = Color.FromArgb(0xCF, 0xEB, 0xDE),
        };
    }
}
