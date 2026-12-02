import type { Metadata } from "next";
import "./globals.css";
export const metadata: Metadata = {title:"Consulta de Notas | Web Tech",description:"Consulta autorizada de NF-e e acesso a XML e DANFE."};
export default function RootLayout({children}:{children:React.ReactNode}) {return <html lang="pt-BR"><body>{children}</body></html>;}
