"use client";

import { FormEvent, useEffect, useRef, useState } from "react";
import JSZip from "jszip";

type FiscalDocument = { nsu: string; schema: string; xml: string; fileName: string; cnpj?: string };
type DistributionResult = { ambiente: string; cnpj: string; cStat: string; xMotivo: string; ultNSU: string; maxNSU: string; documentos: FiscalDocument[]; proximaConsultaEm?: string | null };
type ProtocolResult = { ambiente: string; chave: string; cStat: string; xMotivo: string; protocolo?: string; uf: string };

const API = (process.env.NEXT_PUBLIC_API_URL ?? "").replace(/\/$/, "");
const digits = (value: string) => value.replace(/\D/g, "");
const parseFiscalMetadata = (xml: string) => {
  try {
    const doc = new DOMParser().parseFromString(xml, "application/xml");
    if (doc.querySelector("parsererror")) return { key: "", date: "" };
    const nodes = Array.from(doc.getElementsByTagName("*"));
    const value = (names: string[]) => nodes.find(node => names.includes(node.localName))?.textContent?.trim() ?? "";
    const infNfe = nodes.find(node => node.localName === "infNFe");
    const rawKey = value(["chNFe"]) || infNfe?.getAttribute("Id") || "";
    const rawDate = value(["dhEmi", "dEmi"]);
    const parsedDate = rawDate ? new Date(rawDate) : null;
    return {
      key: rawKey.replace(/^NFe/i, "").replace(/\\D/g, ""),
      date: parsedDate && !Number.isNaN(parsedDate.getTime()) ? parsedDate.toISOString().slice(0, 10) : ""
    };
  } catch {
    return { key: "", date: "" };
  }
};
const xmlIsFullNfe = (xml: string) => {
  const doc = new DOMParser().parseFromString(xml, "application/xml");
  return !doc.querySelector("parsererror") && doc.documentElement.localName === "nfeProc" &&
    doc.getElementsByTagName("protNFe").length > 0 &&
    doc.getElementsByTagName("cStat")[0]?.textContent === "100";
};

export default function Home() {
  const [mode, setMode] = useState<"recebidas" | "emitidas">("recebidas");
  const [key, setKey] = useState("");
  const [cnpj, setCnpj] = useState("");
  const [certificate, setCertificate] = useState<File | null>(null);
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [distributionProgress, setDistributionProgress] = useState("");
  const [cooldownSeconds, setCooldownSeconds] = useState(0);
  const [error, setError] = useState("");
  const [distribution, setDistribution] = useState<DistributionResult | null>(null);
  const [protocol, setProtocol] = useState<ProtocolResult | null>(null);
  const [issuedXml, setIssuedXml] = useState<File | null>(null);
  const [issuedXmlText, setIssuedXmlText] = useState("");
  const [pdfBusy, setPdfBusy] = useState<string | null>(null);
  const [sessionDocuments, setSessionDocuments] = useState<FiscalDocument[]>([]);
  const [documentFilter, setDocumentFilter] = useState<"todos" | "completos" | "eventos">("todos");
  const [documentSearch, setDocumentSearch] = useState("");
  const [dateFrom, setDateFrom] = useState("");
  const [dateTo, setDateTo] = useState("");
  const [selectedDocumentKeys, setSelectedDocumentKeys] = useState<string[]>([]);
  const [zipBusy, setZipBusy] = useState(false);
  const fileRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (cooldownSeconds <= 0) return;
    const timer = window.setInterval(() => setCooldownSeconds(value => Math.max(0, value - 1)), 1000);
    return () => window.clearInterval(timer);
  }, [cooldownSeconds > 0]);

  const cooldownLabel = `${String(Math.floor(cooldownSeconds / 60)).padStart(2, "0")}:${String(cooldownSeconds % 60).padStart(2, "0")}`;
  const completeDocumentCount = sessionDocuments.filter(doc => xmlIsFullNfe(doc.xml)).length;
  const documentKey = (doc: FiscalDocument) => `${doc.cnpj ?? ""}:${doc.nsu}`;
  const sessionFilteredDocuments = sessionDocuments.filter(doc => {
    const complete = xmlIsFullNfe(doc.xml);
    const matchesType = documentFilter === "todos" || (documentFilter === "completos" ? complete : !complete);
    const term = documentSearch.trim().toLocaleLowerCase();
    const metadata = parseFiscalMetadata(doc.xml);
    const matchesSearch = !term || `${doc.cnpj ?? ""} ${doc.nsu} ${doc.schema} ${doc.fileName} ${metadata.key}`.toLocaleLowerCase().includes(term);
    const matchesFrom = !dateFrom || (metadata.date !== "" && metadata.date >= dateFrom);
    const matchesTo = !dateTo || (metadata.date !== "" && metadata.date <= dateTo);
    return matchesType && matchesSearch && matchesFrom && matchesTo;
  });

  function resetResults() { setError(""); setDistribution(null); setProtocol(null); setIssuedXmlText(""); }

  async function queryReceived(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); resetResults(); setBusy(true); setDistributionProgress("Preparando consulta...");
    try {
      if (!API) throw new Error("API não configurada. Defina NEXT_PUBLIC_API_URL.");
      if (cnpj.length !== 14) throw new Error("Informe o CNPJ do certificado com 14 dígitos.");
      if (!certificate || !password) throw new Error("Selecione o certificado A1 e informe a senha.");

      let finalResult: DistributionResult | null = null;
      const collected = new Map<string, FiscalDocument>();
      const maxBatches = 5;
      for (let batch = 1; batch <= maxBatches; batch++) {
        setDistributionProgress(batch === 1
          ? "Consultando distribuição na SEFAZ..."
          : `Buscando próximo lote (${batch}/${maxBatches})...`);
        const data = new FormData();
        data.append("cnpj", cnpj);
        data.append("certificado", certificate);
        data.append("senha", password);
        const response = await fetch(API + "/api/nfe/distribuir", { method: "POST", body: data });
        const body = await response.json().catch(() => null);
        if (!response.ok) {
          if (response.status === 429 && Number.isFinite(Number(body?.segundosRestantes)))
            setCooldownSeconds(Math.max(0, Number(body.segundosRestantes)));
          throw new Error(body?.erro || body?.detail || body?.title || "Falha ao consultar distribuição.");
        }

        const result = body as DistributionResult;
        if (digits(result.cnpj) !== cnpj)
          throw new Error("O CNPJ informado não corresponde ao certificado selecionado.");
        if (result.proximaConsultaEm) {
          const remaining = Math.ceil((new Date(result.proximaConsultaEm).getTime() - Date.now()) / 1000);
          if (remaining > 0) setCooldownSeconds(remaining);
        }
        result.documentos.forEach(doc => {
          const document = { ...doc, cnpj: result.cnpj };
          collected.set(`${document.cnpj}:${document.nsu}`, document);
        });
        finalResult = { ...result, documentos: [...collected.values()] };

        // O protocolo distNSU exige continuidade pelo ultNSU retornado.
        // Para evitar chamadas desnecessárias, para em 137, 656 ou quando a sequência alcança maxNSU.
        if (result.cStat !== "138" || result.ultNSU >= result.maxNSU) break;
      }

      if (!finalResult) throw new Error("A SEFAZ não retornou um resultado de distribuição.");
      setDistribution(finalResult);
      const documents = [...collected.values()];
      setSessionDocuments(current => {
        const merged = new Map(current.map(doc => [`${doc.cnpj}:${doc.nsu}`, doc]));
        documents.forEach(doc => merged.set(`${doc.cnpj}:${doc.nsu}`, doc));
        return [...merged.values()].sort((a, b) => (a.cnpj ?? "").localeCompare(b.cnpj ?? "") || a.nsu.localeCompare(b.nsu));
      });
      if (finalResult.cStat === "656")
        throw new Error("A SEFAZ aplicou bloqueio por consumo indevido. O NSU retornado foi preservado no controle central. Aguarde o prazo informado antes de consultar novamente.");
      if (finalResult.cStat === "138" && finalResult.ultNSU < finalResult.maxNSU)
        setDistributionProgress("Limite de 5 lotes atingido. A sequência foi salva; você pode continuar em outra consulta.");
      else if (finalResult.cStat === "137" || finalResult.ultNSU === finalResult.maxNSU)
        setDistributionProgress("Sincronização concluída. A SEFAZ não indicou novos documentos neste momento.");
      else
        setDistributionProgress("Consulta concluída.");
    } catch (e) {
      setError(e instanceof Error ? e.message : "Erro inesperado na consulta.");
      setDistributionProgress("");
    } finally {
      setPassword(""); setCertificate(null); if (fileRef.current) fileRef.current.value = ""; setBusy(false);
    }
  }

  async function queryProtocol(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); resetResults(); setBusy(true);
    try {
      if (!API) throw new Error("API não configurada. Defina NEXT_PUBLIC_API_URL.");
      if (key.length !== 44) throw new Error("A chave de acesso deve conter 44 dígitos.");
      if (!certificate || !password) throw new Error("Selecione o certificado A1 e informe a senha.");
      const data = new FormData();
      data.append("chave", key); data.append("certificado", certificate); data.append("senha", password);
      const response = await fetch(API + "/api/nfe/consultar-situacao", { method: "POST", body: data });
      const body = await response.json().catch(() => null);
      if (!response.ok) throw new Error(body?.erro || body?.detail || body?.title || "Falha ao consultar protocolo.");
      setProtocol(body as ProtocolResult);
    } catch (e) { setError(e instanceof Error ? e.message : "Erro inesperado na consulta."); }
    finally { setPassword(""); setCertificate(null); if (fileRef.current) fileRef.current.value = ""; setBusy(false); }
  }

  async function validateIssuedXml() {
    setError(""); setIssuedXmlText("");
    try {
      if (!issuedXml) throw new Error("Selecione o XML autorizado exportado pelo emissor.");
      const xml = await issuedXml.text();
      if (!xmlIsFullNfe(xml)) throw new Error("O arquivo precisa ser um nfeProc autorizado, com protocolo e cStat 100.");
      setIssuedXmlText(xml);
    } catch (e) { setError(e instanceof Error ? e.message : "Não foi possível validar o XML."); }
  }

  function downloadXml(doc: FiscalDocument) {
    const blob = new Blob([doc.xml], { type: "application/xml;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a"); a.href = url; a.download = doc.fileName || "NFe.xml"; a.click();
    URL.revokeObjectURL(url);
  }

  async function downloadSessionZip(documents: FiscalDocument[] = sessionFilteredDocuments) {
    if (!documents.length) return;
    setZipBusy(true); setError("");
    try {
      const zip = new JSZip();
      documents.forEach(doc => {
        const safeCnpj = digits(doc.cnpj || "") || "CNPJ";
        const originalName = (doc.fileName || "NFe.xml").replace(/[\\\\/:*?"<>|]/g, "_");
        const extension = originalName.toLowerCase().endsWith(".xml") ? "" : ".xml";
        zip.folder(safeCnpj)?.file(`${doc.nsu}-${originalName}${extension}`, doc.xml);
      });
      const blob = await zip.generateAsync({ type: "blob" });
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a"); a.href = url; a.download = `consulta-notas-${new Date().toISOString().slice(0, 10)}.zip`; a.click();
      URL.revokeObjectURL(url);
    } catch { setError("Não foi possível montar o arquivo ZIP. Tente novamente."); }
    finally { setZipBusy(false); }
  }

  async function downloadDanfe(xml: string, name: string) {
    setPdfBusy(name); setError("");
    try {
      if (!API) throw new Error("API não configurada.");
      const response = await fetch(API + "/api/nfe/danfe", { method: "POST", headers: { "Content-Type": "application/xml" }, body: xml });
      if (!response.ok) {
        const body = await response.json().catch(() => null);
        throw new Error(body?.erro || body?.detail || body?.title || "Não foi possível gerar o DANFE.");
      }
      const blob = await response.blob();
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a"); a.href = url; a.download = name.replace(/\.xml$/i, "") + "-DANFE.pdf"; a.click();
      URL.revokeObjectURL(url);
    } catch (e) { setError(e instanceof Error ? e.message : "Falha ao gerar PDF."); }
    finally { setPdfBusy(null); }
  }

  function certificateFields() {
    return <>
      <div className="field-gap">
        <label htmlFor="certificate">Certificado digital A1</label>
        <div className="file-control"><input ref={fileRef} id="certificate" type="file" accept=".pfx,.p12,application/x-pkcs12" onChange={e => { const file = e.target.files?.[0] ?? null; if (file && file.size > 2_000_000) { setError("O certificado deve ter no máximo 2 MB."); e.target.value = ""; setCertificate(null); return; } setError(""); setCertificate(file); }} required /><small>Arquivo .PFX ou .P12</small></div>
      </div>
      <div className="field-gap">
        <label htmlFor="password">Senha do certificado</label>
        <input id="password" className="text-input" type="password" autoComplete="new-password" value={password} onChange={e => setPassword(e.target.value)} placeholder="Senha do certificado" required />
      </div>
      <div className="security-note"><span className="lock">▣</span><p>Certificado e senha são usados somente durante a consulta e não são armazenados pelo sistema.</p></div>
    </>;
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
        <p>Consulte documentos fiscais destinados ao CNPJ e verifique a situação das notas emitidas.</p>
      </div>
      <div className="mode-switch" role="tablist" aria-label="Tipo de nota">
        <button type="button" role="tab" aria-selected={mode === "recebidas"} className={mode === "recebidas" ? "active" : ""} onClick={() => { setMode("recebidas"); resetResults(); }}>Notas recebidas</button>
        <button type="button" role="tab" aria-selected={mode === "emitidas"} className={mode === "emitidas" ? "active" : ""} onClick={() => { setMode("emitidas"); resetResults(); }}>Notas emitidas</button>
      </div>

      {mode === "recebidas" ? <form className="card" onSubmit={queryReceived}>
        <div className="card-title"><div><h2>Distribuição de notas recebidas</h2><p>Busca documentos destinados ao CNPJ do certificado.</p></div><span className="number">01</span></div>
        <label htmlFor="cnpj">CNPJ do certificado</label>
        <input id="cnpj" className="text-input" inputMode="numeric" autoComplete="off" placeholder="00.000.000/0000-00" value={cnpj} maxLength={14} onChange={e => setCnpj(digits(e.target.value).slice(0,14))} required />
        <div className="key-meta"><span>O NSU e os intervalos de consulta são controlados centralmente para toda a equipe.</span><span>{cnpj.length}/14</span></div>
        {certificateFields()}
        <button className="button" type="submit" disabled={busy || cooldownSeconds > 0 || cnpj.length !== 14 || !certificate || !password}>{busy ? <><span className="spinner"/> {distributionProgress || "Consultando SEFAZ..."}</> : cooldownSeconds > 0 ? <>Aguarde {cooldownLabel} <span>◷</span></> : <>Buscar notas recebidas <span>→</span></>}</button>
          {distributionProgress && !busy && <p className="progress-note" role="status">{distributionProgress}</p>}
      </form> : <div className="card">
        <div className="card-title"><div><h2>Consultar situação da nota emitida</h2><p>Consulta protocolo na SEFAZ autorizadora pela chave.</p></div><span className="number">01</span></div>
        <form onSubmit={queryProtocol}>
          <label htmlFor="accessKey">Chave de acesso da NF-e</label>
          <input id="accessKey" className="text-input key-input" inputMode="numeric" autoComplete="off" placeholder="44 dígitos da chave" value={key} maxLength={44} onChange={e => setKey(digits(e.target.value).slice(0,44))} required minLength={44} />
          <div className="key-meta"><span>Informe os 44 dígitos, sem espaços.</span><span>{key.length}/44</span></div>
          {certificateFields()}
          <button className="button" type="submit" disabled={busy || key.length !== 44 || !certificate || !password}>{busy ? <><span className="spinner"/> Consultando SEFAZ...</> : <>Consultar situação <span>→</span></>}</button>
        </form>
        <div className="divider"/>
        <div className="card-title"><div><h2>Baixar XML e DANFE das emitidas</h2><p>Importe o XML autorizado do sistema emissor.</p></div><span className="number">02</span></div>
        <label htmlFor="issuedXml">XML autorizado</label>
        <div className="file-control"><input id="issuedXml" type="file" accept=".xml,text/xml,application/xml" onChange={e => { setIssuedXml(e.target.files?.[0] ?? null); setIssuedXmlText(""); setError(""); }} /><small>Arquivo .XML</small></div>
        <button type="button" className="button secondary" disabled={!issuedXml} onClick={validateIssuedXml}>Validar XML <span>→</span></button>
        {issuedXmlText && <div className="document"><div><b>NF-e autorizada validada</b><small>{issuedXml?.name}</small></div><div className="actions"><button type="button" onClick={() => { const blob = new Blob([issuedXmlText], {type:"application/xml;charset=utf-8"}); const url = URL.createObjectURL(blob); const a = document.createElement("a"); a.href=url; a.download=issuedXml?.name || "NFe.xml"; a.click(); URL.revokeObjectURL(url); }}>Baixar XML</button><button type="button" onClick={() => downloadDanfe(issuedXmlText, issuedXml?.name || "NFe.xml")} disabled={pdfBusy !== null}>{pdfBusy ? "Gerando..." : "Baixar DANFE PDF"}</button></div></div>}
        <p className="danfe-note">A SEFAZ não fornece o XML completo ao próprio emitente pelo serviço de distribuição. Para emitir o PDF, use o XML autorizado exportado pelo emissor.</p>
      </div>}

      {error && <div className="alert error" role="alert">{error}</div>}

      {protocol && <section className="result">
        <div className="result-head"><div><span className="overline">CONSULTA DE PROTOCOLO</span><h2>{protocol.xMotivo}</h2></div><strong className={protocol.cStat === "100" ? "status good" : "status"}>cStat {protocol.cStat}</strong></div>
        <p className="result-key">Chave: {protocol.chave} · UF: {protocol.uf} · Ambiente: {protocol.ambiente}</p>
        {protocol.protocolo && <p className="result-key">Protocolo: {protocol.protocolo}</p>}
      </section>}

      {distribution && <section className="result">
        <div className="result-head"><div><span className="overline">DISTRIBUIÇÃO DF-e</span><h2>{distribution.xMotivo}</h2></div><strong className={distribution.cStat === "138" || distribution.cStat === "137" ? "status good" : "status"}>cStat {distribution.cStat}</strong></div>
        <p className="result-key">CNPJ: {distribution.cnpj} · Ambiente: {distribution.ambiente}</p>
        <p className="result-key">NSU processado: {distribution.ultNSU} · NSU máximo: {distribution.maxNSU}</p>
        {distribution.documentos.length ? <div className="documents">{distribution.documentos.map((doc, i) => {
          const full = xmlIsFullNfe(doc.xml);
          return <div className="document" key={doc.nsu + i}><div><b>{doc.schema}</b><small>NSU {doc.nsu} · {full ? "XML completo autorizado" : "Resumo/evento fiscal"}</small></div><div className="actions"><button type="button" onClick={() => downloadXml(doc)}>Baixar XML</button>{full && <button type="button" disabled={pdfBusy !== null} onClick={() => downloadDanfe(doc.xml, doc.fileName)}>{pdfBusy === doc.fileName ? "Gerando..." : "DANFE PDF"}</button>}</div></div>;
        })}</div> : <p className="no-doc">Nenhum documento novo foi disponibilizado nesta consulta.</p>}
        {distribution.cStat === "137" && <p className="danfe-note">A SEFAZ não encontrou novos documentos para este CNPJ neste momento.</p>}
      </section>}

      {sessionDocuments.length > 0 && <section className="result workspace">
        <div className="workspace-heading"><div><span className="overline">CENTRAL DE DOCUMENTOS</span><h2>Notas desta sessão</h2><p>Documentos reunidos durante esta sessão do navegador. Nada é salvo como histórico permanente.</p></div><button type="button" className="clear-session" onClick={() => { setSessionDocuments([]); setSelectedDocumentKeys([]); }}>Limpar sessão</button></div>
        <div className="document-stats">
          <div><strong>{sessionDocuments.length}</strong><span>Documentos</span></div>
          <div><strong>{completeDocumentCount}</strong><span>XML completos</span></div>
          <div><strong>{sessionDocuments.length - completeDocumentCount}</strong><span>Resumos/eventos</span></div>
        </div>
        <div className="workspace-tools">
          <input className="text-input" value={documentSearch} onChange={e => setDocumentSearch(e.target.value)} placeholder="Filtrar por CNPJ, chave, NSU ou tipo..." aria-label="Filtrar documentos da sessão" />
          <input className="text-input" type="date" value={dateFrom} onChange={e => setDateFrom(e.target.value)} aria-label="Data inicial dos documentos" title="Data inicial" />
          <input className="text-input" type="date" value={dateTo} min={dateFrom || undefined} onChange={e => setDateTo(e.target.value)} aria-label="Data final dos documentos" title="Data final" />
          <select className="text-input" value={documentFilter} onChange={e => setDocumentFilter(e.target.value as typeof documentFilter)} aria-label="Tipo de documento">
            <option value="todos">Todos os documentos</option><option value="completos">Somente XML completos</option><option value="eventos">Resumos e eventos</option>
          </select>
          <button type="button" className="button zip-button" disabled={!sessionFilteredDocuments.length || zipBusy} onClick={() => downloadSessionZip()}>{zipBusy ? "Compactando..." : `Baixar todos (${sessionFilteredDocuments.length})`}</button>
        </div>
        <div className="selection-toolbar">
          <label><input type="checkbox" checked={sessionFilteredDocuments.length > 0 && sessionFilteredDocuments.every(doc => selectedDocumentKeys.includes(documentKey(doc)))} onChange={event => setSelectedDocumentKeys(current => event.target.checked ? [...new Set([...current, ...sessionFilteredDocuments.map(documentKey)])] : current.filter(key => !sessionFilteredDocuments.some(doc => documentKey(doc) === key)))} /> Selecionar todos os filtrados</label>
          <span>{sessionFilteredDocuments.filter(doc => selectedDocumentKeys.includes(documentKey(doc))).length} selecionado(s)</span>
          <button type="button" disabled={!sessionFilteredDocuments.some(doc => selectedDocumentKeys.includes(documentKey(doc))) || zipBusy} onClick={() => downloadSessionZip(sessionFilteredDocuments.filter(doc => selectedDocumentKeys.includes(documentKey(doc))))}>Baixar selecionados em ZIP</button>
        </div>
        <div className="documents">{sessionFilteredDocuments.map((doc, index) => {
          const full = xmlIsFullNfe(doc.xml);
          const key = documentKey(doc);
          return <div className="document" key={`${doc.cnpj}-${doc.nsu}-${index}`}><label className="document-select"><input type="checkbox" checked={selectedDocumentKeys.includes(key)} onChange={event => setSelectedDocumentKeys(current => event.target.checked ? [...new Set([...current, key])] : current.filter(item => item !== key))} aria-label={`Selecionar documento NSU ${doc.nsu}`} /></label><div><b>{doc.schema}</b><small>CNPJ {doc.cnpj} · NSU {doc.nsu} · {full ? "XML completo autorizado" : "Resumo/evento fiscal"}</small></div><div className="actions"><button type="button" onClick={() => downloadXml(doc)}>XML</button>{full && <button type="button" disabled={pdfBusy !== null} onClick={() => downloadDanfe(doc.xml, doc.fileName)}>{pdfBusy === doc.fileName ? "Gerando..." : "DANFE PDF"}</button>}</div></div>;
        })}</div>
        {!sessionFilteredDocuments.length && <p className="no-doc">Nenhum documento corresponde ao filtro informado.</p>}
      </section>}

      <div className="footnote"><span>WEB TECH</span><span>Uso interno da equipe Web Tech</span></div>
    </section>
  </main>;
}
