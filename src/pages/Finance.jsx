import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useLocation } from "react-router-dom";
import { useLeaveConfirmation, useUnsavedChanges } from "../components/UnsavedChanges/useUnsavedChanges";
import { formsEqual } from "../components/UnsavedChanges/formsEqual";
import { FiPrinter } from "react-icons/fi";
import { openContractPrint } from "../services/contractPrint";
import {
  buildFinancialAnalysis,
  buildContractInvoiceArchiveRows,
  convertAmount,
  formatMoney,
  getAutoAdjustedPaymentDate,
  getContractCurrencyRow,
} from "../services/financeService";
import {
  archiveExpenseInvoice,
  createExpenseInvoice,
  getFinanceDashboard,
  getLiveExchangeRates,
  updateExchangeRate,
  updateExpenseInvoice,
  updatePaymentTracking,
} from "../services/financeApi";
import { getCompanies } from "../services/companiesApi";
import { getContractById } from "../services/contractsApi";
import { exportRowsToExcel } from "../services/excelExport";
import { useAuth } from "../auth/useAuth";
import { ContractPreview } from "./Contracts";
import "./Finance.css";
import Drawer from "../components/Drawer/Drawer";
import ExchangeRateSettings from "../components/Finance/ExchangeRateSettings";
import ExpenseInvoiceTable from "../components/Finance/ExpenseInvoiceTable";
import FinancialAnalysis from "../components/Finance/FinancialAnalysis";
import FinanceStatusCards from "../components/Finance/FinanceStatusCards";
import FinanceTabs from "../components/Finance/FinanceTabs";
import InvoiceArchiveTable from "../components/Finance/InvoiceArchiveTable";
import PaymentMilestoneTable from "../components/Finance/PaymentMilestoneTable";
import FinanceDetail from "../components/FinanceDetail/FinanceDetail";
import ExpenseDetail from "../components/ExpenseDetail/ExpenseDetail";
import {
  ALL_FILTER_VALUE,
  CONTRACT_CURRENCY_OPTION,
  DEFAULT_EXCHANGE_RATES,
  CURRENCIES,
  FINANCE_MODULES,
  FINANCE_TABS,
  STATUS_KEYS,
  STATUS_FILTERS,
} from "../constants/financeConstants";

const NEW_EXPENSE_INVOICE_ROW = {
  id: "new-expense-invoice",
  isNew: true,
  workOrder: "",
  invoiceType: "",
  company: "",
  amount: 0,
  convertedAmount: 0,
  currency: CURRENCIES.try,
  invoiceDate: "",
  dueDays: 0,
  paymentDate: "",
  expectedPaymentDate: "",
  paymentDateDifference: null,
  paymentStatus: "pending",
  invoiceIssued: false,
  invoiceNumber: "",
  statusKey: "pending",
  status: "Bekleyen",
  daysUntilDue: null,
};

const DEFAULT_EXCHANGE_RATE_FORM = {
  [CURRENCIES.eur]: "",
  [CURRENCIES.usd]: "",
};

function buildExchangeRateForm(exchangeRates) {
  return {
    [CURRENCIES.eur]: String(exchangeRates?.[CURRENCIES.eur] ?? ""),
    [CURRENCIES.usd]: String(exchangeRates?.[CURRENCIES.usd] ?? ""),
  };
}

function parseRateInput(value) {
  return Number.parseFloat(String(value).replace(",", "."));
}

function getPaymentExportColumns({ companyLabel, displayCurrency }) {
  return [
    { label: "Sözleşme No", width: 130, value: (row) => row.contractNumber },
    { label: companyLabel, width: 180, value: (row) => row.company },
    { label: "İş Emri No", width: 110, value: (row) => row.workOrder },
    { label: "Parça Ref. No", width: 160, value: (row) => row.referenceNumber },
    {
      label: "Sözleşme Bedeli",
      width: 140,
      value: (row) => {
        const originalAmount = formatMoney(row.contractAmount, row.contractCurrency);

        if (row.contractCurrency === (row.displayCurrency || displayCurrency)) {
          return originalAmount;
        }

        return `${originalAmount} / ${formatMoney(row.convertedContractAmount, displayCurrency)}`;
      },
    },
    {
      label: "Hakediş Şartı",
      width: 260,
      value: (row) =>
        row.subMilestone
          ? `${row.milestoneCondition} (${row.subMilestone})`
          : row.milestoneCondition,
    },
    { label: "Vade", width: 70, value: (row) => row.activeDueDays },
    { label: "Onay Tarihi", width: 110, value: (row) => row.approvalDate || "" },
    {
      label: "Ödeme / Tahsilat Tarihi",
      width: 150,
      value: (row) => row.paymentDate || "",
    },
    {
      label: "Fatura Kesildi",
      width: 120,
      value: (row) => (row.invoiceIssued ? "Evet" : "Hayır"),
    },
    { label: "Fatura No", width: 130, value: (row) => row.invoiceNumber || "" },
    {
      label: "Tutar",
      width: 130,
      value: (row) => formatMoney(row.convertedAmount, row.displayCurrency || displayCurrency),
    },
    { label: "Durum", width: 120, value: (row) => row.status },
  ];
}

function getExpenseExportColumns({ displayCurrency }) {
  return [
    { label: "İş Emri", width: 110, value: (row) => row.workOrder },
    { label: "Gider Türü", width: 150, value: (row) => row.invoiceType },
    { label: "Firma", width: 190, value: (row) => row.company },
    {
      label: "Tutar",
      width: 130,
      value: (row) => formatMoney(row.convertedAmount, displayCurrency),
    },
    { label: "Fatura Tarihi", width: 120, value: (row) => row.invoiceDate || "" },
    {
      label: "Fatura Kesildi",
      width: 120,
      value: (row) => (row.invoiceIssued ? "Evet" : "Hayır"),
    },
    { label: "Fatura No", width: 130, value: (row) => row.invoiceNumber || "" },
    { label: "Vade", width: 70, value: (row) => row.dueDays },
    { label: "Ödeme Tarihi", width: 120, value: (row) => row.paymentDate || "" },
    {
      label: "Hesaplanan Vade Tarihi",
      width: 150,
      value: (row) => row.expectedPaymentDate || "",
    },
    { label: "Durum", width: 120, value: (row) => row.status },
  ];
}

function getInvoiceArchiveExportColumns({ displayCurrency }) {
  return [
    { label: "Kaynak", width: 150, value: (row) => row.sourceLabel },
    { label: "Belge / Sözleşme", width: 160, value: (row) => row.documentNumber },
    { label: "Firma", width: 190, value: (row) => row.company },
    { label: "İş Emri", width: 110, value: (row) => row.workOrder || "" },
    { label: "Fatura No", width: 140, value: (row) => row.invoiceNumber || "" },
    { label: "Fatura Tarihi", width: 120, value: (row) => row.invoiceDate || "" },
    {
      label: "Tutar",
      width: 160,
      value: (row) => {
        const originalAmount = formatMoney(row.originalAmount, row.currency);

        if (row.currency === displayCurrency) {
          return originalAmount;
        }

        return `${originalAmount} / ${formatMoney(row.convertedAmount, displayCurrency)}`;
      },
    },
    { label: "Durum", width: 120, value: (row) => row.status },
  ];
}

function Finance() {
  const { search: locationSearch } = useLocation();
  const invoiceLink = new URLSearchParams(locationSearch).get("invoiceId");
  const openedInvoiceLink = useRef(null);
  const { can } = useAuth();
  const [financeData, setFinanceData] = useState({
    paymentMilestones: [],
    expenseInvoices: [],
    exchangeRates: DEFAULT_EXCHANGE_RATES,
  });
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [detailUpdateError, setDetailUpdateError] = useState("");
  const [inlineUpdateError, setInlineUpdateError] = useState("");
  const [detailUpdateSubmitting, setDetailUpdateSubmitting] = useState(false);
  const [detailArchiveSubmitting, setDetailArchiveSubmitting] = useState(false);
  const [exchangeRateForm, setExchangeRateForm] = useState(
    DEFAULT_EXCHANGE_RATE_FORM,
  );
  const [exchangeRateError, setExchangeRateError] = useState("");
  const [exchangeRateSubmitting, setExchangeRateSubmitting] = useState(false);
  const [exchangeRateFetching, setExchangeRateFetching] = useState(false);
  const [activeTab, setActiveTab] = useState(FINANCE_MODULES.supplier);
  const [searchText, setSearchText] = useState("");
  const [statusFilter, setStatusFilter] = useState(STATUS_KEYS.all);
  const [companyFilter, setCompanyFilter] = useState(ALL_FILTER_VALUE);
  const [workOrderFilter, setWorkOrderFilter] = useState(ALL_FILTER_VALUE);
  const [dateStart, setDateStart] = useState("");
  const [dateEnd, setDateEnd] = useState("");
  const [displayCurrency, setDisplayCurrency] = useState(CURRENCIES.eur);
  const [showContractCurrency, setShowContractCurrency] = useState(false);
  const [expenseViewMode, setExpenseViewMode] = useState("grouped");
  const [reportMode, setReportMode] = useState("general");
  const [reportMonth, setReportMonth] = useState("");
  const [reportWorkOrder, setReportWorkOrder] = useState(ALL_FILTER_VALUE);
  const [selectedRow, setSelectedRow] = useState(null);
  const [selectedRowId, setSelectedRowId] = useState(null);
  const [companyOptions, setCompanyOptions] = useState([]);
  const [previewContract, setPreviewContract] = useState(null);
  const [previewContractLoading, setPreviewContractLoading] = useState(false);
  const [previewContractError, setPreviewContractError] = useState("");
  const requestLeave = useLeaveConfirmation();
  const savedRatesRef = useRef(DEFAULT_EXCHANGE_RATE_FORM);
  const [savedRateForm, setSavedRateForm] = useState(DEFAULT_EXCHANGE_RATE_FORM);
  useUnsavedChanges(can("expenses.edit") && !formsEqual(exchangeRateForm, savedRateForm), {
    scope: "finance-rates", busy: exchangeRateSubmitting || exchangeRateFetching,
    onDiscard: () => setExchangeRateForm(savedRateForm),
  });

  const loadFinanceDashboard = useCallback(async ({ signal, replaceRates = false } = {}) => {
    await Promise.resolve();

    try {
      setError("");
      const data = await getFinanceDashboard({ signal });
      const exchangeRates = data.exchangeRates || DEFAULT_EXCHANGE_RATES;

      setFinanceData({
        paymentMilestones: data.paymentMilestones || [],
        expenseInvoices: data.expenseInvoices || [],
        exchangeRates,
      });
      const nextRates = buildExchangeRateForm(exchangeRates);
      const previousRates = savedRatesRef.current;
      setExchangeRateForm(current => replaceRates || formsEqual(current, previousRates) ? nextRates : current);
      savedRatesRef.current = nextRates;
      setSavedRateForm(nextRates);
    } catch (requestError) {
      if (requestError.name !== "AbortError") {
        setError("Finans verileri yüklenirken bir hata oluştu.");
      }
    } finally {
      if (!signal?.aborted) {
        setLoading(false);
      }
    }
  }, []);

  const loadCompanyOptions = useCallback(async ({ signal } = {}) => {
    try {
      const data = await getCompanies({ companyType: "all", signal });
      setCompanyOptions(data || []);
    } catch (requestError) {
      if (requestError.name !== "AbortError") {
        setCompanyOptions([]);
      }
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    const timeoutId = window.setTimeout(() => {
      loadFinanceDashboard({ signal: controller.signal });
      loadCompanyOptions({ signal: controller.signal });
    }, 0);

    return () => {
      window.clearTimeout(timeoutId);
      controller.abort();
    };
  }, [loadCompanyOptions, loadFinanceDashboard]);

  const supplierRows = useMemo(
    () =>
      financeData.paymentMilestones
        .filter((row) => row.financeTab === FINANCE_TABS.supplier)
        .map((row) => ({
          ...row,
          convertedAmount: convertAmount(
            row.amount,
            row.currency,
            displayCurrency,
            financeData.exchangeRates,
            row,
          ),
          convertedContractAmount: convertAmount(
            row.contractAmount,
            row.contractCurrency,
            displayCurrency,
            financeData.exchangeRates,
            row,
          ),
        })),
    [displayCurrency, financeData],
  );

  const customerRows = useMemo(
    () =>
      financeData.paymentMilestones
        .filter((row) => row.financeTab === FINANCE_TABS.customer)
        .map((row) => ({
          ...row,
          convertedAmount: convertAmount(
            row.amount,
            row.currency,
            displayCurrency,
            financeData.exchangeRates,
            row,
          ),
          convertedContractAmount: convertAmount(
            row.contractAmount,
            row.contractCurrency,
            displayCurrency,
            financeData.exchangeRates,
            row,
          ),
        })),
    [displayCurrency, financeData],
  );

  const paymentRows = useMemo(() => {
    const rows = activeTab === FINANCE_MODULES.supplier ? supplierRows
      : activeTab === FINANCE_MODULES.customer ? customerRows : [];
    return showContractCurrency
      ? rows.map((row) => getContractCurrencyRow(row, financeData.exchangeRates))
      : rows;
  }, [activeTab, customerRows, supplierRows, showContractCurrency, financeData.exchangeRates]);

  const expenseRows = useMemo(
    () =>
      financeData.expenseInvoices.map((row) => ({
        ...row,
        convertedAmount: convertAmount(
          row.amount,
          row.currency,
          displayCurrency,
          financeData.exchangeRates,
        ),
      })),
    [displayCurrency, financeData],
  );

  useEffect(() => {
    if (!invoiceLink || loading || error || !can("finance.view")) return;
    if (openedInvoiceLink.current === invoiceLink) return;
    const row = expenseRows.find(item => item.id === invoiceLink);
    const timer = setTimeout(() => {
      openedInvoiceLink.current = invoiceLink;
      if (!row) { setError("Fatura bulunamadı veya arşivlenmiş."); return; }
      setActiveTab(FINANCE_MODULES.expenses);
      setDetailUpdateError("");
      setSelectedRowId(row.id);
      setSelectedRow(row);
    }, 0);
    return () => clearTimeout(timer);
  }, [invoiceLink, loading, error, can, expenseRows]);

  const invoiceArchiveRows = useMemo(
    () => [
      ...buildContractInvoiceArchiveRows(
        supplierRows,
        "Tedarikçi Ödemesi",
        "supplier",
      ),
      ...buildContractInvoiceArchiveRows(
        customerRows,
        "Müşteri Tahsilatı",
        "customer",
      ),
      ...expenseRows
        .filter((row) => row.invoiceIssued)
        .map((row) => ({
          archiveId: `expense-${row.id}`,
          sourceLabel: "Ek Gider Faturası",
          documentNumber: row.invoiceType || "-",
          company: row.company,
          workOrder: row.workOrder,
          invoiceNumber: row.invoiceNumber,
          invoiceDate: row.invoiceDate,
          originalAmount: row.amount,
          convertedAmount: row.convertedAmount,
          currency: row.currency,
          status: row.status,
        })),
    ].sort((first, second) =>
      (second.invoiceDate || "").localeCompare(first.invoiceDate || ""),
    ),
    [customerRows, expenseRows, supplierRows],
  );

  const analysisWorkOrders = useMemo(
    () =>
      [
        ...new Set(
          [...customerRows, ...supplierRows, ...expenseRows]
            .map((row) => row.workOrder)
            .filter(Boolean),
        ),
      ].sort((a, b) => a.localeCompare(b, "tr", { numeric: true })),
    [customerRows, expenseRows, supplierRows],
  );

  const analysisReport = useMemo(
    () =>
      buildFinancialAnalysis({
        customerRows,
        supplierRows,
        expenseRows,
        mode: reportMode,
        workOrder: reportWorkOrder,
        month: reportMonth,
      }),
    [
      customerRows,
      expenseRows,
      reportMode,
      reportMonth,
      reportWorkOrder,
      supplierRows,
    ],
  );

  const companies = useMemo(
    () =>
      [...new Set(paymentRows.map((row) => row.company))].sort((a, b) =>
        a.localeCompare(b, "tr"),
      ),
    [paymentRows],
  );

  const companyRows = useMemo(
    () =>
      companyFilter === ALL_FILTER_VALUE
        ? paymentRows
        : paymentRows.filter((row) => row.company === companyFilter),
    [companyFilter, paymentRows],
  );

  const paymentStats = useMemo(() => {
    const result = {
      [STATUS_KEYS.all]: 0,
      [STATUS_KEYS.paid]: 0,
      [STATUS_KEYS.pending]: 0,
      [STATUS_KEYS.approaching]: 0,
      [STATUS_KEYS.overdue]: 0,
    };

    companyRows.forEach((row) => {
      const targetDate =
        row.paymentDate || row.approvalDate || row.contractDate;
      const matchesDate =
        (!dateStart || (targetDate && targetDate >= dateStart)) &&
        (!dateEnd || (targetDate && targetDate <= dateEnd));

      if (!matchesDate) return;

      for (const key of [STATUS_KEYS.all, row.statusKey]) {
        if (showContractCurrency) {
          if (typeof result[key] !== "object") result[key] = {};
          result[key][row.displayCurrency] = (result[key][row.displayCurrency] || 0) + row.convertedAmount;
        } else {
          result[key] += row.convertedAmount;
        }
      }
    });

    return result;
  }, [companyRows, dateEnd, dateStart, showContractCurrency]);

  const expenseCompanies = useMemo(
    () =>
      [...new Set(expenseRows.map((row) => row.company))].sort((a, b) =>
        a.localeCompare(b, "tr"),
      ),
    [expenseRows],
  );

  const expenseWorkOrders = useMemo(
    () =>
      [...new Set(expenseRows.map((row) => row.workOrder))].sort((a, b) =>
        a.localeCompare(b, "tr", { numeric: true }),
      ),
    [expenseRows],
  );

  const expenseBaseRows = useMemo(
    () =>
      expenseRows.filter((row) => {
        const matchesCompany =
          companyFilter === ALL_FILTER_VALUE || row.company === companyFilter;
        const matchesWorkOrder =
          workOrderFilter === ALL_FILTER_VALUE || row.workOrder === workOrderFilter;
        const matchesDate =
          (!dateStart || row.invoiceDate >= dateStart) &&
          (!dateEnd || row.invoiceDate <= dateEnd);

        return matchesCompany && matchesWorkOrder && matchesDate;
      }),
    [
      companyFilter,
      dateEnd,
      dateStart,
      expenseRows,
      workOrderFilter,
    ],
  );

  const expenseStats = useMemo(() => {
    const result = {
      [STATUS_KEYS.all]: 0,
      [STATUS_KEYS.paid]: 0,
      [STATUS_KEYS.pending]: 0,
      [STATUS_KEYS.approaching]: 0,
      [STATUS_KEYS.overdue]: 0,
    };

    expenseBaseRows.forEach((row) => {
      result[STATUS_KEYS.all] += row.convertedAmount;
      result[row.statusKey] += row.convertedAmount;
    });

    return result;
  }, [expenseBaseRows]);

  const filteredRows = companyRows.filter((row) => {
    const search = searchText.trim().toLocaleLowerCase("tr-TR");
    const targetDate =
      row.paymentDate || row.approvalDate || row.contractDate;
    const matchesSearch =
      !search ||
      row.contractNumber.toLocaleLowerCase("tr-TR").includes(search) ||
      row.company.toLocaleLowerCase("tr-TR").includes(search) ||
      row.workOrder.toLocaleLowerCase("tr-TR").includes(search) ||
      row.referenceNumber.toLocaleLowerCase("tr-TR").includes(search) ||
      row.milestoneCondition.toLocaleLowerCase("tr-TR").includes(search);
    const matchesStatus =
      statusFilter === STATUS_KEYS.all || row.statusKey === statusFilter;
    const matchesDate =
      (!dateStart || (targetDate && targetDate >= dateStart)) &&
      (!dateEnd || (targetDate && targetDate <= dateEnd));

    return matchesSearch && matchesStatus && matchesDate;
  });

  const filteredExpenseRows = expenseBaseRows
    .filter((row) => {
      const search = searchText.trim().toLocaleLowerCase("tr-TR");
      const matchesSearch =
        !search ||
        row.workOrder.toLocaleLowerCase("tr-TR").includes(search) ||
        row.invoiceType.toLocaleLowerCase("tr-TR").includes(search) ||
        row.company.toLocaleLowerCase("tr-TR").includes(search);
      const matchesStatus =
        statusFilter === STATUS_KEYS.all || row.statusKey === statusFilter;

      return matchesSearch && matchesStatus;
    })
    .sort((first, second) => {
      if (expenseViewMode === "chrono") {
        return first.invoiceDate.localeCompare(second.invoiceDate);
      }

      const workOrderComparison = first.workOrder.localeCompare(
        second.workOrder,
        "tr",
        { numeric: true },
      );

      return (
        workOrderComparison ||
        first.invoiceDate.localeCompare(second.invoiceDate)
      );
    });

  const filteredInvoiceArchiveRows = invoiceArchiveRows.filter((row) => {
    const search = searchText.trim().toLocaleLowerCase("tr-TR");
    const matchesSearch =
      !search ||
      row.sourceLabel.toLocaleLowerCase("tr-TR").includes(search) ||
      row.documentNumber.toLocaleLowerCase("tr-TR").includes(search) ||
      row.company.toLocaleLowerCase("tr-TR").includes(search) ||
      (row.workOrder || "").toLocaleLowerCase("tr-TR").includes(search) ||
      (row.invoiceNumber || "").toLocaleLowerCase("tr-TR").includes(search);
    const matchesDate =
      (!dateStart || (row.invoiceDate && row.invoiceDate >= dateStart)) &&
      (!dateEnd || (row.invoiceDate && row.invoiceDate <= dateEnd));

    return matchesSearch && matchesDate;
  });

  const changePaymentModule = (module) => {
    setActiveTab(module);
    setStatusFilter(STATUS_KEYS.all);
    setCompanyFilter(ALL_FILTER_VALUE);
    setWorkOrderFilter(ALL_FILTER_VALUE);
    setSearchText("");
    setSelectedRow(null);
    setSelectedRowId(null);
    setDetailUpdateError("");
    setInlineUpdateError("");
    setDetailArchiveSubmitting(false);
  };

  async function handlePaymentTrackingSave(payload) {
    if (!selectedRow) return;

    try {
      setDetailUpdateSubmitting(true);
      setDetailUpdateError("");
      await updatePaymentTracking(selectedRow.id, payload);
      await loadFinanceDashboard();
      setSelectedRow(null);
      setSelectedRowId(null);
    } catch (requestError) {
      setDetailUpdateError(
        requestError.message || "Ödeme takibi güncellenemedi.",
      );
    } finally {
      setDetailUpdateSubmitting(false);
    }
  }

  async function handleExpenseInvoiceSave(payload) {
    if (!selectedRow) return;

    try {
      setDetailUpdateSubmitting(true);
      setDetailUpdateError("");

      if (selectedRow.isNew) {
        await createExpenseInvoice(payload);
      } else {
        await updateExpenseInvoice(selectedRow.id, payload);
      }

      await loadFinanceDashboard();
      setSelectedRow(null);
      setSelectedRowId(null);
    } catch (requestError) {
      setDetailUpdateError(
        requestError.message || "Fatura bilgileri güncellenemedi.",
      );
    } finally {
      setDetailUpdateSubmitting(false);
    }
  }

  async function handleExpenseInvoiceBatchSave(drafts) {
    if (!selectedRow?.isNew || drafts.length === 0) return [];

    setDetailUpdateSubmitting(true);
    setDetailUpdateError("");
    const results = [];
    try {
      // Keep each request independent: one invalid invoice must not hide the
      // successfully saved records from the user.
      for (const draft of drafts) {
        try {
          const created = await createExpenseInvoice(draft.payload);
          results.push({ draftId: draft.draftId, ok: true, created });
        } catch (requestError) {
          results.push({
            draftId: draft.draftId,
            ok: false,
            error: requestError.message || "Fatura kaydedilemedi.",
          });
        }
      }
      await loadFinanceDashboard();
      return results;
    } catch (requestError) {
      setDetailUpdateError(
        requestError.message || "Fatura listesi yenilenemedi.",
      );
      return results;
    } finally {
      setDetailUpdateSubmitting(false);
    }
  }

  function handleCreateExpenseInvoice() {
    setDetailUpdateError("");
    setSelectedRow({ ...NEW_EXPENSE_INVOICE_ROW });
    setSelectedRowId(null);
  }

  async function handleExpenseInvoiceArchive() {
    if (!selectedRow || selectedRow.isNew || detailArchiveSubmitting) return;

    const confirmed = window.confirm(
      `${selectedRow.company} faturası silinenlere taşınacak. Bu fatura finans toplamlarına dahil edilmez. Devam edilsin mi?`,
    );

    if (!confirmed) return;

    try {
      setDetailArchiveSubmitting(true);
      setDetailUpdateError("");
      await archiveExpenseInvoice(selectedRow.id);
      await loadFinanceDashboard();
      setSelectedRow(null);
      setSelectedRowId(null);
    } catch (requestError) {
      setDetailUpdateError(
        requestError.message || "Fatura silinenlere taşınamadı.",
      );
    } finally {
      setDetailArchiveSubmitting(false);
    }
  }

  async function handlePaymentInlineUpdate(row, changes) {
    const invoiceFieldsChanged =
      Object.hasOwn(changes, "invoiceIssued") ||
      Object.hasOwn(changes, "invoiceNumber");
    const invoiceIssued = changes.invoiceIssued ?? Boolean(row.invoiceIssued);
    const invoiceNumber = invoiceIssued
      ? String(changes.invoiceNumber ?? row.invoiceNumber ?? "").trim()
      : "";

    if (invoiceFieldsChanged && invoiceIssued && !invoiceNumber) {
      setInlineUpdateError("Fatura kesildiyse fatura no zorunludur.");
      return;
    }

    const activeDueDays = changes.activeDueDays ?? row.activeDueDays;
    const dueDaysOverride =
      activeDueDays === row.defaultDueDays ? null : activeDueDays;
    const approvalDate = (changes.approvalDate ?? row.approvalDate) || null;
    const shouldAutoAdjustPaymentDate =
      can("payments.edit") &&
      !Object.hasOwn(changes, "paymentDate") &&
      (Object.hasOwn(changes, "approvalDate") ||
        Object.hasOwn(changes, "activeDueDays"));
    const paymentDate = shouldAutoAdjustPaymentDate
      ? getAutoAdjustedPaymentDate({
          currentApprovalDate: row.approvalDate,
          currentDueDays: row.activeDueDays,
          currentPaymentDate: row.paymentDate,
          nextApprovalDate: approvalDate,
          nextDueDays: activeDueDays,
        }) || null
      : (changes.paymentDate ?? row.paymentDate) || null;

    const payload = {
      approvalDate,
      paymentDate,
      status: changes.paymentStatus ?? row.paymentStatus,
      dueDaysOverride,
      ...(invoiceFieldsChanged
        ? {
            invoiceIssued,
            invoiceNumber: invoiceIssued ? invoiceNumber : null,
          }
        : {}),
    };

    try {
      setInlineUpdateError("");
      await updatePaymentTracking(row.id, payload);
      await loadFinanceDashboard();

      setSelectedRow((currentRow) =>
        currentRow?.id === row.id
          ? {
              ...currentRow,
              ...changes,
              activeDueDays,
              approvalDate,
              paymentDate,
              paymentStatus: changes.paymentStatus ?? row.paymentStatus,
              invoiceIssued,
              invoiceNumber,
            }
          : currentRow,
      );
    } catch (requestError) {
      const message =
        requestError.message || "Ödeme bilgileri güncellenemedi.";
      setInlineUpdateError(message);
      throw requestError;
    }
  }

  async function handlePaymentInvoiceInlineUpdate(row, invoiceFields) {
    return handlePaymentInlineUpdate(row, invoiceFields);
  }

  async function handleExpenseInvoiceInlineUpdate(row, invoiceFields) {
    if (invoiceFields.invoiceIssued && !invoiceFields.invoiceNumber.trim()) {
      setInlineUpdateError("Fatura kesildiyse fatura no zorunludur.");
      return;
    }

    const payload = {
      companyId: row.companyId || null,
      workOrderNumber: row.workOrder === "GENEL" ? null : row.workOrder || null,
      invoiceType: row.invoiceType || null,
      expenseTypeId: row.expenseTypeId || null,
      description: row.company,
      amount: row.amount,
      currency: row.currency,
      invoiceDate: row.invoiceDate,
      dueDays: row.dueDays,
      paymentDate: row.paymentDate || null,
      status: row.paymentStatus,
      invoiceIssued: invoiceFields.invoiceIssued,
      invoiceNumber: invoiceFields.invoiceIssued
        ? invoiceFields.invoiceNumber.trim()
        : null,
    };

    try {
      setInlineUpdateError("");
      await updateExpenseInvoice(row.id, payload);
      await loadFinanceDashboard();

      setSelectedRow((currentRow) =>
        currentRow?.id === row.id
          ? {
              ...currentRow,
              invoiceIssued: invoiceFields.invoiceIssued,
              invoiceNumber: invoiceFields.invoiceIssued
                ? invoiceFields.invoiceNumber.trim()
                : "",
            }
          : currentRow,
      );
    } catch (requestError) {
      const message =
        requestError.message || "Fatura bilgileri güncellenemedi.";
      setInlineUpdateError(message);
      throw requestError;
    }
  }

  function handleInvoiceInlineValidationError(message) {
    setInlineUpdateError(message);
  }

  function handlePaymentExcelExport(exportRows = filteredRows) {
    if (!can("documents.export")) return;
    const moduleTitle =
      activeTab === FINANCE_MODULES.customer
        ? "Müşteri Tahsilatları"
        : "Tedarikçi Ödemeleri";
    const filenamePrefix =
      activeTab === FINANCE_MODULES.customer
        ? "musteri-tahsilatlari"
        : "tedarikci-odemeleri";

    exportRowsToExcel({
      filenamePrefix,
      title: moduleTitle,
      description: `${exportRows.length} kayıt aktarılıyor. Para birimi: ${showContractCurrency ? "Sözleşmedeki para birimi" : displayCurrency}`,
      columns: getPaymentExportColumns({ companyLabel, displayCurrency }),
      rows: exportRows,
    });
  }

  function handleExpenseExcelExport(exportRows = filteredExpenseRows) {
    if (!can("documents.export")) return;
    exportRowsToExcel({
      filenamePrefix: "ek-gider-faturalari",
      title: "Ek Gider Faturaları",
      description: `${filteredExpenseRows.length} kayıt aktarılıyor. Para birimi: ${displayCurrency}`,
      columns: getExpenseExportColumns({ displayCurrency }),
      rows: exportRows,
    });
  }

  function handleInvoiceArchiveExcelExport(exportRows = filteredInvoiceArchiveRows) {
    if (!can("documents.export")) return;
    exportRowsToExcel({
      filenamePrefix: "arsivlenen-faturalar",
      title: "Arşivlenenler",
      description: `${filteredInvoiceArchiveRows.length} faturası kesilmiş kayıt aktarılıyor. Para birimi: ${displayCurrency}`,
      columns: getInvoiceArchiveExportColumns({ displayCurrency }),
      rows: exportRows,
    });
  }

  async function handlePreviewContract(contractId) {
    if (!contractId) return;

    setPreviewContract(null);
    setPreviewContractError("");
    setPreviewContractLoading(true);

    try {
      const contract = await getContractById(contractId);
      setPreviewContract(contract);
    } catch (requestError) {
      setPreviewContractError(
        requestError.message || "Sözleşme önizlemesi yüklenemedi.",
      );
    } finally {
      setPreviewContractLoading(false);
    }
  }

  function closeContractPreview() {
    setPreviewContract(null);
    setPreviewContractError("");
    setPreviewContractLoading(false);
  }

  function handleExchangeRateChange(event) {
    const { name, value } = event.target;

    setExchangeRateForm((currentForm) => ({
      ...currentForm,
      [name]: value,
    }));
  }

  async function handleExchangeRateSubmit(event) {
    event.preventDefault();

    const eurRate = parseRateInput(exchangeRateForm[CURRENCIES.eur]);
    const usdRate = parseRateInput(exchangeRateForm[CURRENCIES.usd]);

    if (!Number.isFinite(eurRate) || eurRate <= 0) {
      setExchangeRateError("EUR kuru sıfırdan büyük olmalıdır.");
      return;
    }

    if (!Number.isFinite(usdRate) || usdRate <= 0) {
      setExchangeRateError("USD kuru sıfırdan büyük olmalıdır.");
      return;
    }

    try {
      setExchangeRateSubmitting(true);
      setExchangeRateError("");

      await Promise.all([
        updateExchangeRate(CURRENCIES.eur, { rateToTry: eurRate }),
        updateExchangeRate(CURRENCIES.usd, { rateToTry: usdRate }),
      ]);

      await loadFinanceDashboard({ replaceRates: true });
    } catch (requestError) {
      setExchangeRateError(
        requestError.message || "Kur bilgileri güncellenemedi.",
      );
    } finally {
      setExchangeRateSubmitting(false);
    }
  }

  async function handleFetchLiveExchangeRates() {
    const confirmed = window.confirm(
      "Güncel TCMB EUR/USD satış kurları çekilecek ve mevcut kur değerlerinin üzerine kaydedilecek. Devam etmek istiyor musunuz?",
    );

    if (!confirmed) return;

    try {
      setExchangeRateFetching(true);
      setExchangeRateError("");

      const liveRates = await getLiveExchangeRates();
      const eurRate = Number(liveRates?.exchangeRates?.[CURRENCIES.eur]);
      const usdRate = Number(liveRates?.exchangeRates?.[CURRENCIES.usd]);

      if (!Number.isFinite(eurRate) || !Number.isFinite(usdRate)) {
        throw new Error("Canlı kur verisi beklenen formatta gelmedi.");
      }

      await Promise.all([
        updateExchangeRate(CURRENCIES.eur, {
          rateToTry: eurRate,
          effectiveDate: liveRates.effectiveDate,
        }),
        updateExchangeRate(CURRENCIES.usd, {
          rateToTry: usdRate,
          effectiveDate: liveRates.effectiveDate,
        }),
      ]);

      setExchangeRateForm(buildExchangeRateForm({
        [CURRENCIES.eur]: eurRate,
        [CURRENCIES.usd]: usdRate,
      }));

      await loadFinanceDashboard({ replaceRates: true });
    } catch (requestError) {
      setExchangeRateError(
        requestError.message || "Güncel kur bilgileri çekilemedi.",
      );
    } finally {
      setExchangeRateFetching(false);
    }
  }

  const paymentModule =
    activeTab === FINANCE_MODULES.supplier ||
    activeTab === FINANCE_MODULES.customer;
  const expenseModule = activeTab === FINANCE_MODULES.expenses;
  const invoiceArchiveModule = activeTab === FINANCE_MODULES.invoiceArchive;
  const companyLabel =
    activeTab === FINANCE_MODULES.customer ? "Müşteri" : "Tedarikçi";
  const transactionLabel =
    activeTab === FINANCE_MODULES.customer ? "Tahsilat" : "Ödeme";
  const activeStats = expenseModule ? expenseStats : paymentStats;

  return (
    <>
      <FinanceTabs
        activeTab={activeTab}
        onTabChange={module => requestLeave(() => changePaymentModule(module), ["finance-inline", "finance-detail"])}
      />

      {loading && (
        <div className="finance-status">Finans verileri yükleniyor...</div>
      )}

      {!loading && error && (
        <div className="finance-status error">{error}</div>
      )}

      {!loading && (paymentModule || expenseModule) && (
        <FinanceStatusCards
          statusFilters={STATUS_FILTERS}
          statusFilter={statusFilter}
          onStatusFilterChange={setStatusFilter}
          activeStats={activeStats}
          mixedCurrencies={paymentModule && showContractCurrency}
          displayCurrency={displayCurrency}
          expenseModule={expenseModule}
          transactionLabel={transactionLabel}
        />
      )}

      {!loading && (
        can("expenses.edit") && <ExchangeRateSettings
          form={exchangeRateForm}
          error={exchangeRateError}
          saving={exchangeRateSubmitting}
          fetchingLiveRates={exchangeRateFetching}
          onChange={handleExchangeRateChange}
          onSubmit={handleExchangeRateSubmit}
          onFetchLiveRates={handleFetchLiveExchangeRates}
        />
      )}

      {!loading && inlineUpdateError && (
        <div className="finance-status error">{inlineUpdateError}</div>
      )}

      {!loading && (
        <div className="dashboard-section">
          {paymentModule && (
            <PaymentMilestoneTable
              activeTab={activeTab}
              rows={filteredRows}
              companies={companies}
              companyLabel={companyLabel}
              companyFilter={companyFilter}
              setCompanyFilter={setCompanyFilter}
              dateStart={dateStart}
              setDateStart={setDateStart}
              dateEnd={dateEnd}
              setDateEnd={setDateEnd}
              displayCurrency={showContractCurrency ? CONTRACT_CURRENCY_OPTION : displayCurrency}
              setDisplayCurrency={(value) => {
                setShowContractCurrency(value === CONTRACT_CURRENCY_OPTION);
                if (value !== CONTRACT_CURRENCY_OPTION) setDisplayCurrency(value);
              }}
              setStatusFilter={setStatusFilter}
              searchText={searchText}
              setSearchText={setSearchText}
              selectedRowId={selectedRowId}
              setSelectedRow={(row) => {
                setDetailUpdateError("");
                setInlineUpdateError("");
                setSelectedRow(row);
              }}
              setSelectedRowId={setSelectedRowId}
              onExportExcel={handlePaymentExcelExport}
              onPaymentInlineUpdate={handlePaymentInlineUpdate}
              onInvoiceInlineUpdate={handlePaymentInvoiceInlineUpdate}
              onInvoiceInlineValidationError={handleInvoiceInlineValidationError}
            />
          )}
          {activeTab === FINANCE_MODULES.expenses && (
            <ExpenseInvoiceTable
              rows={filteredExpenseRows}
              expenseCompanies={expenseCompanies}
              expenseWorkOrders={expenseWorkOrders}
              companyFilter={companyFilter}
              setCompanyFilter={setCompanyFilter}
              workOrderFilter={workOrderFilter}
              setWorkOrderFilter={setWorkOrderFilter}
              dateStart={dateStart}
              setDateStart={setDateStart}
              dateEnd={dateEnd}
              setDateEnd={setDateEnd}
              displayCurrency={displayCurrency}
              setDisplayCurrency={setDisplayCurrency}
              setStatusFilter={setStatusFilter}
              searchText={searchText}
              setSearchText={setSearchText}
              expenseViewMode={expenseViewMode}
              setExpenseViewMode={setExpenseViewMode}
              selectedRowId={selectedRowId}
              setSelectedRow={(row) => {
                setDetailUpdateError("");
                setInlineUpdateError("");
                setSelectedRow(row);
              }}
              setSelectedRowId={setSelectedRowId}
              onCreateInvoice={handleCreateExpenseInvoice}
              onExportExcel={handleExpenseExcelExport}
              onInvoiceInlineUpdate={handleExpenseInvoiceInlineUpdate}
              onInvoiceInlineValidationError={handleInvoiceInlineValidationError}
            />
          )}
          {invoiceArchiveModule && !can("finance.view") && <p>Fatura arşivi: ***</p>}
          {invoiceArchiveModule && can("finance.view") && (
            <InvoiceArchiveTable
              rows={filteredInvoiceArchiveRows}
              dateStart={dateStart}
              setDateStart={setDateStart}
              dateEnd={dateEnd}
              setDateEnd={setDateEnd}
              displayCurrency={displayCurrency}
              setDisplayCurrency={setDisplayCurrency}
              searchText={searchText}
              setSearchText={setSearchText}
              onExportExcel={handleInvoiceArchiveExcelExport}
            />
          )}
          {activeTab === FINANCE_MODULES.analysis && !can("finance.view") && <p>Finansal bilgiler: ***</p>}
          {activeTab === FINANCE_MODULES.analysis && can("finance.view") && (
            <FinancialAnalysis
              analysisReport={analysisReport}
              analysisWorkOrders={analysisWorkOrders}
              reportMode={reportMode}
              setReportMode={setReportMode}
              reportMonth={reportMonth}
              setReportMonth={setReportMonth}
              reportWorkOrder={reportWorkOrder}
              setReportWorkOrder={setReportWorkOrder}
              displayCurrency={displayCurrency}
              setDisplayCurrency={setDisplayCurrency}
            />
          )}
        </div>
      )}
      <Drawer
        isOpen={!!selectedRow}
        guardScope="finance-detail"
        onClose={() => {
          setSelectedRow(null);
          setDetailUpdateError("");
          setDetailArchiveSubmitting(false);
        }}
        title={
          expenseModule && selectedRow?.isNew
            ? "Yeni Fatura"
            : expenseModule
              ? "Fatura Detayı"
              : `${transactionLabel} Detayı`
        }
        subtitle={
          expenseModule ? selectedRow?.company : selectedRow?.contractNumber
        }
        width={expenseModule && selectedRow?.isNew ? 760 : 520}
      >
        {expenseModule ? (
          <ExpenseDetail
            key={selectedRow?.id}
            selectedRow={selectedRow}
            displayCurrency={displayCurrency}
            error={detailUpdateError}
            saving={detailUpdateSubmitting}
            archiving={detailArchiveSubmitting}
            mode={selectedRow?.isNew ? "create" : "edit"}
            companyOptions={companyOptions}
            existingInvoices={expenseRows}
            onCompanyCreated={(company) => setCompanyOptions((current) =>
              [...current.filter((item) => item.id !== company.id), company]
                .sort((a, b) => a.name.localeCompare(b.name, "tr")))}
            onSave={handleExpenseInvoiceSave}
            onSaveBatch={handleExpenseInvoiceBatchSave}
            onArchive={handleExpenseInvoiceArchive}
          />
        ) : (
          <FinanceDetail
            key={selectedRow?.id}
            selectedRow={selectedRow}
            displayCurrency={displayCurrency}
            error={detailUpdateError}
            saving={detailUpdateSubmitting}
            onSave={handlePaymentTrackingSave}
            onPreviewContract={handlePreviewContract}
          />
        )}
      </Drawer>

      <Drawer
        isOpen={previewContractLoading || !!previewContract || !!previewContractError}
        onClose={closeContractPreview}
        width={980}
        hideHeader
        actions={
          previewContract && can("documents.export") && (
            <button
              type="button"
              className="contract-preview-print-btn"
              onClick={() => openContractPrint(previewContract.id)}
              aria-label="Sözleşme çıktısı al veya PDF olarak kaydet"
              title="Çıktı al / PDF olarak kaydet"
            >
              <FiPrinter aria-hidden="true" />
            </button>
          )
        }
      >
        {previewContractLoading && (
          <div className="finance-status">Sözleşme önizlemesi yükleniyor...</div>
        )}

        {!previewContractLoading && previewContractError && (
          <div className="finance-status error">{previewContractError}</div>
        )}

        {!previewContractLoading && previewContract && (
          <ContractPreview
            contract={previewContract}
            onCancel={closeContractPreview}
          />
        )}
      </Drawer>
    </>
  );
}

export default Finance;
