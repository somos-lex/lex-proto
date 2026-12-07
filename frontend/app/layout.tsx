import type { Metadata, Viewport } from "next";
import { Poppins } from "next/font/google";
import "./globals.css";
import { AuthProvider } from "@/contexts/AuthContext";
import { MenuProvider } from "@/contexts/MenuContext";
import { Navbar } from "@/components/Navbar";
import { Pie } from "@/components/Pie";
import { SCRIPT_APARIENCIA } from "@/lib/apariencia";

// Manual de marca: Bold (titulares), Medium (subtítulos, etiquetas, botones,
// datos), Regular (cuerpo), Light solo en tamaños grandes. Por eso 300/400/500/700
// y no los 600 u otros pesos intermedios que traía Onest.
const poppins = Poppins({
  variable: "--font-poppins",
  subsets: ["latin", "latin-ext"],
  weight: ["300", "400", "500", "700"],
  display: "swap",
});

export const metadata: Metadata = {
  title: "LEX — Talento universitario a un clic",
  description:
    "LEX conecta estudiantes universitarios con clientes que necesitan su talento.",
};

export const viewport: Viewport = {
  viewportFit: "cover",
};

export default function RootLayout({
  children,
}: Readonly<{
  children: React.ReactNode;
}>) {
  return (
    // data-theme="light" es el default del servidor; el script de apariencia lo
    // corrige antes del primer pintado (por eso suppressHydrationWarning).
    <html
      lang="es"
      data-theme="light"
      suppressHydrationWarning
      className={`${poppins.variable} h-full antialiased`}
    >
      <head>
        {/* Ternario y no &&: un "" suelto en <head> rompe la hidratación. */}
        {SCRIPT_APARIENCIA ? (
          <script dangerouslySetInnerHTML={{ __html: SCRIPT_APARIENCIA }} />
        ) : null}
      </head>
      <body className="flex min-h-full flex-col bg-canvas text-ink">
        <a
          href="#contenido"
          className="sr-only rounded-control bg-surface px-3.5 py-2.5 font-medium text-ink shadow-float focus:not-sr-only focus:fixed focus:top-3 focus:left-3 focus:z-50"
        >
          Saltar al contenido
        </a>
        <AuthProvider>
          <MenuProvider>
            <Navbar />
            <main id="contenido" tabIndex={-1} className="flex-1 outline-none">
              {children}
            </main>
            <Pie />
          </MenuProvider>
        </AuthProvider>
      </body>
    </html>
  );
}
