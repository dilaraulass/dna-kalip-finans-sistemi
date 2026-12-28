import { useEffect, useState } from "react";
import { getProjectFinance } from "../../services/projectsApi";
import { formatDate } from "../../services/tableDisplay";
import { Link } from "react-router-dom";
import { useAuth } from "../../auth/useAuth";
import ProjectFinanceOverride from "./ProjectFinanceOverride";

const groups = [
  ["customerContracts", "Müşteri sözleşmeleri", "customer"],
  ["supplierContracts", "Tedarikçi sözleşmeleri", "supplier"],
  ["expenseInvoices", "Ek gider faturaları", "expenses"],
];
const profits = [
  ["projectedProfit", "Öngörülen proje kârı", "Müşteri sözleşmeleri − tedarikçi sözleşmeleri − bağımsız ek giderler. Gerçekleşmiş net kâr değildir."],
  ["contractMargin", "Sözleşme bazlı kâr", "Müşteri sözleşmeleri − tedarikçi sözleşmeleri. Faturalar dahil değildir."],
  ["invoiceCostDifference", "Fatura maliyetine göre fark", "Müşteri sözleşmeleri − ek gider faturaları. Tahsilat veya gerçekleşmiş net kâr değildir."],
];
const displayMoney = (amount, currency = "TRY") => amount == null ? "Hesaplanamadı" :
  `${Number(amount).toLocaleString("tr-TR", { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${currency}`;

export default function ProjectFinanceDetail({ id, initialGroup, onUpdated }) {
  const { can } = useAuth();
  const [data, setData] = useState(null);
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    getProjectFinance(id, controller.signal).then((value) => {
      if (!controller.signal.aborted) setData(value);
    }).catch((err) => {
      if (!controller.signal.aborted) setError(err.message);
    });
    return () => controller.abort();
  }, [id, revision]);

  if (error) return <div className="companies-status error" role="alert">{error}{" "}
    <button type="button" className="companies-secondary-btn" onClick={() => {
      setError("");
      setRevision((value) => value + 1);
    }}>Tekrar dene</button>
  </div>;
  if (!data) return <p className="companies-status" role="status">Finans özeti yükleniyor…</p>;

  return <div className="project-finance-detail">
    <div><h3>İş emri: {data.workOrderNumber}</h3>
      <p>Aktif sözleşmeler ve arşivlenmemiş ek gider faturaları. Toplamlar TRY cinsindendir.</p>
    </div>
    {data.hasUnclassifiedOverlap && <p className="project-finance-note" role="status">
      {data.needsClassification} faturanın maliyet sınıfı veya sözleşme bağlantısı kontrol edilmeli. Öngörülen kâr hesaplanmadı.
    </p>}
    {data.missingRates > 0 && <p className="project-finance-note" role="status">
      {data.missingRates} belge için kullanılabilir kur bulunamadı. Bu belgeleri içeren toplamlar hesaplanmadı.
    </p>}
    {groups.map(([key, label, kind]) => <details key={key} className="project-finance-group" open={initialGroup === kind || undefined}>
      <summary><span>{label} <small>({data[key].lines.length} kayıt)</small></span><strong>{displayMoney(data[key].total)}</strong></summary>
      {data[key].overrideReason && <p className="project-finance-note">
        Manuel fiyat girişi. Otomatik toplam: {displayMoney(data[key].automaticTotal)}. Gerekçe: {data[key].overrideReason}
        {kind === "expenses" && data[key].lines.some(line => line.costKind === "contract") &&
          " Sözleşmeye dahil faturalar bulunduğu için bu manuel toplamdan öngörülen kâr hesaplanmaz."}
      </p>}
      {!data[key].lines.length ? <p>Bağlı kayıt yok.</p> : <div className="projects-table-wrap">
        <table className="projects-table">
          <thead><tr>{["Belge no", "Firma", "Tür", "Belge tarihi", "Orijinal tutar", "TRY karşılığı"].map((column) =>
            <th key={column} scope="col">{column}</th>)}</tr></thead>
          <tbody>{data[key].lines.map((line) => <tr key={line.id}>
            <td>{kind !== "expenses" && can("contracts.view")
              ? <Link className="project-link" to={`/contracts?contractId=${encodeURIComponent(line.id)}`}>{line.number || "Sözleşmeyi aç"}</Link>
              : kind === "expenses"
                ? <Link className="project-link" to={`/finance?invoiceId=${encodeURIComponent(line.id)}`}>{line.number || "Faturayı aç"}</Link>
                : line.number || "—"}</td><td>{line.company || "—"}</td><td>{line.type || "—"}
              {line.costKind && <small className="project-finance-rate">{
                line.costKind === "contract" ? `Sözleşmeye dahil: ${line.supplierContractNumber}`
                  : line.costKind === "independent" ? "Bağımsız ek gider"
                    : line.costKind === "invalid-contract" ? "Sözleşme bağlantısını kontrol edin" : "Sınıflandırılmamış"
              }</small>}
            </td>
            <td>{formatDate(line.date)}</td><td>{displayMoney(line.amount, line.currency)}</td>
            <td>{displayMoney(line.amountTry)}
              {line.rateSource && <small className="project-finance-rate">{line.rateSource === "fixed" ? "Sabit kur" : formatDate(line.rateDate)}:
                {" "}{line.rateToTry.toLocaleString("tr-TR", { maximumFractionDigits: 6 })}</small>}
            </td>
          </tr>)}</tbody>
        </table>
      </div>}
      {can("finance.edit") && <details className="project-override-control">
        <summary>Manuel tutarı düzenle</summary>
        <ProjectFinanceOverride key={`${key}:${data.version}`} id={id} kind={kind} group={data[key]} version={data.version}
          onSaved={() => { setData(null); setRevision(value => value + 1); onUpdated?.(); }} />
      </details>}
    </details>)}
    <div className="project-finance-margins">
      {profits.map(([key, label, description]) => <details key={key} className="project-finance-group" open={initialGroup === "profit" && key === "projectedProfit" || undefined}>
        <summary><span>{label}</span><strong>{displayMoney(data[key])}</strong></summary>
        <p>{description}</p>
        {key === "projectedProfit" && data.independentExpenses != null &&
          <p>Hesaba giren bağımsız ek giderler: {displayMoney(data.independentExpenses)}</p>}
      </details>)}
    </div>
    <small>Kur: Sözleşmede sabit kur varsa o kullanılır. Diğer belgelerde, belge tarihindeki veya önceki en yakın kayıtlı kur kullanılır.</small>
  </div>;
}
