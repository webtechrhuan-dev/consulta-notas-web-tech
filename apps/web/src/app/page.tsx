"use client";

import { FormEvent, useRef, useState } from "react";

type FiscalDocument = { nsu: string; schema: string; xml: string; fileName: string };
type ApiResult = { ambiente: string; cStat: string; xMotivo: string; chave: string; documentos: FiscalDocument[] };

export default function Home() {
  const [key, setKey] = useState("");
  const [certificate, setCertificate] = useState<File | null>(null);
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [result, setResult] = useState<ApiResult | null>(null);
  const fileRef = useRef<HTMLInputElement>(null);

  async function submit(event: FormEvent<HTMLFormElement>) {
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
      <form className="card" onSubmit={submit}>
        <div className="card-title"><div><h2>Nova consulta</h2><p>Preencha os dados para localizar o documento.</p></div><span className="number">01</span></div>
        <label htmlFor="accessKey">Chave de acesso da NF-e</label>
        <input id="accessKey" className="text-input key-input" inputMode="numeric" autoComplete="off" placeholder="44 dígitos da chave de acesso" value={key} maxLength={44} onChange={e => setKey(e.target.value.replace(/\D/g, "").slice(0,44))} required minLength={44} />
        <div className="key-meta"><span>Digite os 44 números, sem espaços.</span><span>{key.length}/44</span></div>
        <div className="field-gap">
          <label htmlFor="certificate">Certificado digital A1</label>
          <div className="file-control"><input ref={fileRef} id="certificate" type="file" accept=".pfx,.p12,application/x-pkcs12" onChange={e => { const file = e.target.files?.[0] ?? null; if (file && file.size > 2_000_000) { setError("O certificado deve ter no máximo 2 MB."); e.target.value = ""; setCertificate(null); return; } setError(""); setCertificate(file); }} required /><small>Arquivo .PFX ou .P12</small></div>
        </div>
        <div className="field-gap">
          <label htmlFor="password">Senha do certificado</label>
          <input id="password" className="text-input" type="password" autoComplete="new-password" value={password} onChange={e => setPassword(e.target.value)} placeholder="Digite a senha do certificado" required />
        </div>
        <div className="security-note"><span className="lock">▣</span><p>O certificado e a senha são utilizados somente durante a consulta. Não são armazenados pelo sistema.</p></div>
        <button className="button" type="submit" disabled={busy || key.length !== 44 || !certificate || !password}>{busy ? <><span className="spinner"/> Consultando SEFAZ...</> : <>Consultar nota <span>→</span></>}</button>
        {error && <div className="alert error" role="alert">{error}</div>}
      </form>
      {result && <section className="result">
        <div className="result-head"><div><span className="overline">RETORNO DA SEFAZ</span><h2>{result.xMotivo}</h2></div><strong className={result.cStat === "138" ? "status good" : "status"}>cStat {result.cStat}</strong></div>
        <p className="result-key">Chave: {result.chave} · Ambiente: {result.ambiente}</p>
        {result.documentos.length ? <div className="documents">{result.documentos.map((doc, i) => <div className="document" key={doc.nsu + i}><div><b>{doc.schema || "Documento fiscal"}</b><small>NSU {doc.nsu || "—"}</small></div><button type="button" onClick={() => download(doc)}>Baixar XML ↓</button></div>)}</div> : result.cStat === "641" ? <div className="no-doc"><b>Esta NF-e foi emitida pelo próprio CNPJ do certificado.</b><p>A SEFAZ não permite que o emitente recupere a própria nota pelo serviço de Distribuição de DF-e. Isso não é falha do ConsultaNotas.</p><p><b>Como obter o XML:</b> exporte o XML autorizado pelo sistema que emitiu a nota. Para consultar notas recebidas, utilize o certificado do destinatário ou de outro participante autorizado que conste na NF-e. Se for destinatário, pode ser necessário registrar a manifestação da operação.</p></div> : <p className="no-doc">A SEFAZ não disponibilizou o XML completo. Confira o motivo retornado acima, a participação do CNPJ na NF-e e as regras de distribuição.</p>}
        <p className="danfe-note">A geração do DANFE em PDF será implementada após validar o retorno real do XML autorizado.</p>
      </section>}
      <div className="footnote"><span>WEB TECH</span><span>Uso interno da equipe Web Tech</span></div>
    </section>
  </main>;
}
