import { useEffect, useState } from "react";
import { getProjectContracts } from "../../services/projectsApi";
import { formatDate } from "../../services/tableDisplay";
import { Link } from "react-router-dom";

const sections = [["musteri", "Müşteri sözleşmeleri"], ["tedarikci", "Tedarikçi sözleşmeleri"]];
const statuses = { active: "Aktif", draft: "Taslak", pending: "Tamamlanmayı bekliyor" };

export default function ProjectContracts({ id, molds, companies }) {
  const [result, setResult] = useState(null);
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    getProjectContracts(id, signal).then((rows) => {
      if (!signal.aborted) setResult({ rows });
    }).catch((err) => {
      if (!signal.aborted) setResult({ error: err.message });
    });
    return () => controller.abort();
  }, [id, attempt]);

  return <fieldset className="project-contracts">
    <legend>Bağlı sözleşmeler</legend>
    {!result ? <small role="status">Sözleşmeler yükleniyor…</small> : result.error ?
      <div role="alert" className="companies-status error">{result.error}{" "}
        <button type="button" className="companies-secondary-btn" onClick={() => {
          setResult(null);
          setAttempt((value) => value + 1);
        }}>Tekrar dene</button>
      </div> : <>{sections.map(([tab, title]) => {
        const rows = result.rows.filter((contract) => contract.financeTab === tab);
        const activeCustomer = tab === "musteri" && rows.some(row => row.workflowStatus === "active");
        return <section key={tab}>
          <h3>{title}{tab === "musteri" && <>{" "}<span className={activeCustomer ? "project-state completed" : "project-state"}>
            {activeCustomer ? "OK" : "NOK"}
          </span></>}</h3>
          {rows.length === 0 ? <small>Görüntülenebilir bağlı sözleşme yok.</small> :
            <div className="projects-table-wrap"><table className="projects-table">
              <thead><tr>{["Sözleşme no", "Firma", "Tür", "Sözleşme tarihi", "Durum"].map((label) =>
                <th key={label} scope="col">{label}</th>)}{tab === "tedarikci" && <th scope="col">Kapsadığı kalıplar</th>}</tr></thead>
              <tbody>{rows.map((row) => <tr key={row.id}>
                <td><Link className="project-link" to={`/contracts?contractId=${encodeURIComponent(row.id)}`}>{row.contractNumber}</Link></td>
                <td>{row.companyName || "—"}</td><td>{row.contractType || "—"}</td>
                <td>{formatDate(row.contractDate)}</td>
                <td><span className={row.workflowStatus === "active" ? "project-state completed" : "project-state"}>
                  {statuses[row.workflowStatus] || "Bilinmiyor"}
                </span></td>
                {tab === "tedarikci" && <td>{row.moldNumbers?.length ? row.moldNumbers.map((number) => `Kalıp ${number}`).join(", ") : "Atanmadı"}</td>}
              </tr>)}</tbody>
            </table></div>}
        </section>;
      })}
      {molds.some(mold => mold.suppliers.length) && <section>
        <h3>Kalıp bazında tedarikçi durumu</h3>
        <small>OK: Aktif sözleşme var. NOK: Görüntülenebilir aktif sözleşme yok. İç üretimde sözleşme aranmaz.</small>
        <div className="projects-table-wrap"><table className="projects-table">
          <thead><tr><th scope="col">Kalıp</th><th scope="col">Tedarikçi</th><th scope="col">Sözleşme durumu</th></tr></thead>
          <tbody>{molds.flatMap(mold => mold.suppliers.map(supplier => {
            const active = !supplier.isInHouse && result.rows.some(row => row.financeTab === "tedarikci" &&
              row.companyId === supplier.companyId && row.workflowStatus === "active" && row.moldNumbers.includes(mold.number));
            const name = supplier.isInHouse ? "DNA — İç üretim" : companies.find(c => c.id === supplier.companyId)?.name || "—";
            return <tr key={`${mold.number}:${supplier.companyId ?? "internal"}`}><td>Kalıp {mold.number}</td><td>{name}</td>
              <td><span className={active ? "project-state completed" : "project-state"}>{supplier.isInHouse ? "Uygulanmaz" : active ? "OK" : "NOK"}</span></td></tr>;
          }))}</tbody>
        </table></div>
      </section>}
      </>}
  </fieldset>;
}
