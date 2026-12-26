"use client";

import { FormEvent, useRef, useState } from "react";

type FiscalDocument = { nsu: string; schema: string; xml: string; fileName: string };
type ApiResult = { ambiente: string; cStat: string; xMotivo: string; chave: string; documentos: FiscalDocument[] };

export default function Home() {
  const [mode, setMode] = useState<"recebidas" | "emitidas">("recebidas");
  const [key, setKey] = useState("");
  const [issuedXml, setIssuedXml] = useState<File | null>(null);
  const [issuedXmlText, setIssuedXmlText] = useState("");
  const [certificate, setCertificate] = useState<File | null>(null);
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [result, setResult] = useState<ApiResult | null>(null);
  const fileRef = useRef<HTMLInputElement>(null);

  async function submit(event: FormEvent<HTMLFormElement>) {
    if (mode === "emitidas") {
      event.preventDefault();
      setError(""); setResult(null);
      try {
        if (!issuedXml) throw new Error("Selecione o XML autorizado da NF-e emitida.");
        const xml = await issuedXml.text();
        const parsed = new DOMParser().parseFromString(xml, "application/xml");
        if (parsed.querySelector("parsererror")) throw new Error("O arquivo selecionado não contém um XML válido.");
        const root = parsed.documentElement.localName;
        if (root !== "nfeProc" || !parsed.getElementsByTagName("protNFe").length)
          throw new Error("O arquivo precisa ser um nfeProc autorizado, com protocolo. XML de envio ou resumo não gera DANFE.");
        const status = parsed.getElementsByTagName("cStat")[0]?.textContent;
        if (status !== "100") throw new Error("A NF-e não consta como autorizada (cStat 100).");
        setIssuedXmlText(xml);
      } catch (e) { setError(e instanceof Error ? e.message : "Não foi possível validar o XML."); }
      return;
    }
    event.preventDefault();
    setError(""); setResult(null); setBusy(true);
    try {
      if (!certificate) throw new Error("Selecione o certificado digital A1.");
      const data = new FormData();
      data.append("chave", key);
      data.append("certificado", certificate);
      data.append("senha", password);
      const base = (process.env.NEXT_PUBLIC_API_URL ?? "").replace(/\/$/, "");
      if (!base) throw new Error("A API ainda não está configurada. Defina NEXT_PUBLIC_API_URL.");
      const response = await fetch(base + "/api/nfe/consultar-chave", { method: "POST", body: data });
      const body = await response.json().catch(() => null);
      if (!response.ok) throw new Error(body?.erro || body?.detail || body?.title || "Não foi possível concluir a consulta.");
      setResult(body as ApiResult);
      setPassword("");
      setCertificate(null);
      if (fileRef.current) fileRef.current.value = "";
    } catch (e) {
      setError(e instanceof Error ? e.message : "Ocorreu um erro inesperado.");
    } finally { setPassword(""); setCertificate(null); if (fileRef.current) fileRef.current.value = ""; setBusy(false); }
  }

  function download(doc: FiscalDocument) {
    const blob = new Blob([doc.xml], { type: "application/xml;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url; a.download = doc.fileName || `NFe-${key}.xml`; a.click();
    URL.revokeObjectURL(url);
  }

  return <main className="page">
    <header className="header">
      <a className="logo" href="#"><span className="logo-symbol">W</span><span>WEB<span className="logo-accent">TECH</span></span></a>
      <span className="internal"><i /> USO INTERNO</span>
    </header>
    <section className="content">
      <div className="intro">
        <span className="overline">CONSULTA FISCAL</span>
        <h1>Consulta de <em>NF-e</em></h1>
        <p>Consulte documentos fiscais diretamente na SEFAZ utilizando o certificado digital A1 do cliente.</p>
      </div>
      <div className="mode-switch" role="tablist" aria-label="Tipo de nota">
        <button type="button" role="tab" aria-selected={mode === "recebidas"} className={mode === "recebidas" ? "active" : ""} onClick={() => { setMode("recebidas"); setError(""); setIssuedXmlText(""); }}>Notas recebidas</button>
        <button type="button" role="tab" aria-selected={mode === "emitidas"} className={mode === "emitidas" ? "active" : ""} onClick={() => { setMode("emitidas"); setError(""); setResult(null); }}>Notas emitidas</button>
      </div>
      <form className="card" onSubmit={submit}>
        <div className="card-title"><div><h2>{mode === "recebidas" ? "Consultar notas recebidas" : "Documentos de notas emitidas"}</h2><p>{mode === "recebidas" ? "Consulte uma NF-e destinada ao CNPJ do certificado." : "Importe o XML autorizado exportado pelo sistema emissor."}</p></div><span className="number">01</span></div>
        {mode === "recebidas" ? <><label htmlFor="accessKey">Chave de acesso da NF-e</label>
        <input id="accessKey" className="text-input key-input" inputMode="numeric" autoComplete="off" placeholder="44 dígitos da chave de acesso" value={key} maxLength={44} onChange={e => setKey(e.target.value.replace(/\D/g, "").slice(0,44))} required minLength={44} />
        <div className="key-meta"><span>Digite os 44 números, sem espaços.</span><span>{key.length}/44</span></div></> : <><label htmlFor="issuedXml">XML autorizado da NF-e emitida</label><div className="file-control"><input id="issuedXml" type="file" accept=".xml,text/xml,application/xml" onChange={e => { setIssuedXml(e.target.files?.[0] ?? null); setIssuedXmlText(""); setError(""); }} /><small>Arquivo .XML</small></div><p className="key-meta">A SEFAZ não distribui o XML completo ao próprio emitente. Use o XML exportado pelo emissor.</p></>}
        {mode === "recebidas" && <>
        <div className="field-gap">
          <label htmlFor="certificate">Certificado digital A1</label>
          <div className="file-control"><input ref={fileRef} id="certificate" type="file" accept=".pfx,.p12,application/x-pkcs12" onChange={e => { const file = e.target.files?.[0] ?? null; if (file && file.size > 2_000_000) { setError("O certificado deve ter no máximo 2 MB."); e.target.value = ""; setCertificate(null); return; } setError(""); setCertificate(file); }} required /><small>Arquivo .PFX ou .P12</small></div>
        </div>
        <div className="field-gap">
          <label htmlFor="password">Senha do certificado</label>
          <input id="password" className="text-input" type="password" autoComplete="new-password" value={password} onChange={e => setPassword(e.target.value)} placeholder="Digite a senha do certificado" required />
        </div>
        <div className="security-note"><span className="lock">▣</span><p>O certificado e a senha são utilizados somente durante a consulta. Não são armazenados pelo sistema.</p></div>
        <button className="button" type="submit" disabled={mode === "recebidas" ? busy || key.length !== 44 || !certificate || !password : !issuedXml}>{mode === "recebidas" ? busy ? <><span className="spinner"/> Consultando SEFAZ...</> : <>Consultar nota <span>→</span></> : <>Validar XML emitido <span>→</span></>}</button>
        </>}
        {error && <div className="alert error" role="alert">{error}</div>}
      </form>
      {issuedXmlText && <section className="result"><div className="result-head"><div><span className="overline">XML VALIDADO</span><h2>NF-e emitida autorizada</h2></div><strong className="status good">cStat 100</strong></div><p className="no-doc">O XML autorizado foi validado localmente. Nenhum arquivo foi enviado ao servidor.</p><button type="button" className="button" onClick={() => { const blob = new Blob([issuedXmlText], {type:"application/xml;charset=utf-8"}); const url = URL.createObjectURL(blob); const a = document.createElement("a"); a.href=url; a.download=issuedXml?.name || "NFe.xml"; a.click(); URL.revokeObjectURL(url); }}>Baixar XML <span>↓</span></button><p className="danfe-note">A geração do DANFE PDF ainda depende da implementação do renderizador fiscal.</p></section>}\n      {result && <section className="result">
        <div className="result-head"><div><span className="overline">RETORNO DA SEFAZ</span><h2>{result.xMotivo}</h2></div><strong className={result.cStat === "138" ? "status good" : "status"}>cStat {result.cStat}</strong></div>
        <p className="result-key">Chave: {result.chave} · Ambiente: {result.ambiente}</p>
        {result.documentos.length ? <div className="documents">{result.documentos.map((doc, i) => <div className="document" key={doc.nsu + i}><div><b>{doc.schema || "Documento fiscal"}</b><small>NSU {doc.nsu || "—"}</small></div><button type="button" onClick={() => download(doc)}>Baixar XML ↓</button></div>)}</div> : result.cStat === "641" ? <div className="no-doc"><b>Esta NF-e foi emitida pelo próprio CNPJ do certificado.</b><p>A SEFAZ não permite que o emitente recupere a própria nota pelo serviço de Distribuição de DF-e. Isso não é falha do ConsultaNotas.</p><p><b>Como obter o XML:</b> exporte o XML autorizado pelo sistema que emitiu a nota. Para consultar notas recebidas, utilize o certificado do destinatário ou de outro participante autorizado que conste na NF-e. Se for destinatário, pode ser necessário registrar a manifestação da operação.</p></div> : <p className="no-doc">A SEFAZ não disponibilizou o XML completo. Confira o motivo retornado acima, a participação do CNPJ na NF-e e as regras de distribuição.</p>}
        <p className="danfe-note">A geração do DANFE em PDF será implementada após validar o retorno real do XML autorizado.</p>
      </section>}
      <div className="footnote"><span>WEB TECH</span><span>Uso interno da equipe Web Tech</span></div>
    </section>
  </main>;
}
