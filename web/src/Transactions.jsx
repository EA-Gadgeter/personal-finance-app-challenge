import React, { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Link, useLocation, useSearch } from 'wouter';
import { submitAuth } from './auth-api.js';
import { FilterPanel } from './FilterPanel.jsx';
import {
  categories, pageSize, readTransactionQuery, sorts, transactionQuery, transactionUrl, transactionsPath,
} from './transaction-query.js';

const icons = import.meta.glob('../../starter-code/assets/images/icon-{search,sort-mobile,filter-mobile,caret-left,caret-right,nav-*}.svg', {
  eager: true, import: 'default', query: '?url',
});
const avatars = import.meta.glob('../../starter-code/assets/images/avatars/*.jpg', {
  eager: true, import: 'default', query: '?no-inline',
});
const amounts = new Intl.NumberFormat('en-US', {
  style: 'currency', currency: 'USD', signDisplay: 'exceptZero',
});
const dates = new Intl.DateTimeFormat('en-GB', {
  day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC',
});

function icon(name) {
  return icons[`../../starter-code/assets/images/icon-${name}.svg`];
}

export function Transactions({ heading, onSignedOut }) {
  const query = useSearch();
  const [, navigate] = useLocation();
  const criteria = readTransactionQuery(query);
  const scope = transactionQuery({ ...criteria, page: 1 });
  const apiUrl = `/api/transactions${transactionQuery(criteria)}`;
  const [draft, setDraft] = useState(criteria.search);
  const [openPanel, setOpenPanel] = useState(null);
  const [attempt, setAttempt] = useState(0);
  const [result, setResult] = useState(null);
  const [signingOut, setSigningOut] = useState(false);
  const [signOutFailed, setSignOutFailed] = useState(false);
  const seenSession = useRef(false);
  const searchTimer = useRef(null);
  const signOutRequest = useRef(null);
  const current = result?.url === apiUrl && result.attempt === attempt ? result : null;
  const previousPage = result?.scope === scope ? result.data : null;

  useLayoutEffect(() => {
    setDraft(readTransactionQuery(query).search);
    return () => clearTimeout(searchTimer.current);
  }, [query]);
  useEffect(() => () => signOutRequest.current?.abort(), []);

  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    async function load() {
      try {
        const response = await fetch(apiUrl, { signal });
        if (signal.aborted) return;
        if (response.status === 401) {
          onSignedOut(seenSession.current);
          return;
        }
        if (!response.ok) throw new Error('Transactions request failed');
        const data = await response.json();
        if (signal.aborted) return;
        seenSession.current = true;
        setResult({ url: apiUrl, scope, attempt, data });

        const requested = readTransactionQuery(query);
        if (requested.page !== data.page) {
          navigate(transactionUrl({ ...requested, page: data.page }), { replace: true });
        }
      } catch {
        if (!signal.aborted) setResult({ url: apiUrl, scope, attempt, failed: true });
      }
    }
    load();
    return () => controller.abort();
  }, [apiUrl, attempt, navigate, onSignedOut, query, scope]);

  function updateSearch(value) {
    setDraft(value);
    clearTimeout(searchTimer.current);
    searchTimer.current = setTimeout(() => {
      const search = value.trim();
      if (search !== criteria.search) navigate(transactionUrl({ ...criteria, search, page: 1 }));
    }, 300);
  }

  function selectCriterion(name, value) {
    if (criteria[name] !== value) {
      navigate(transactionUrl({ ...criteria, [name]: value, search: draft.trim(), page: 1 }));
    }
  }

  function showPanel(name, open) {
    setOpenPanel((currentPanel) => {
      if (open) return name;
      return currentPanel === name ? null : currentPanel;
    });
  }

  async function signOut() {
    const controller = new AbortController();
    signOutRequest.current = controller;
    setSigningOut(true);
    setSignOutFailed(false);
    try {
      const response = await submitAuth('logout', undefined, controller.signal);
      if (controller.signal.aborted) return;
      if (response.ok || response.status === 401) {
        onSignedOut(response.status === 401);
        return;
      }
    } catch {
      if (controller.signal.aborted) return;
    }
    setSignOutFailed(true);
    setSigningOut(false);
  }

  const pageCount = Math.ceil((previousPage?.totalCount ?? 0) / pageSize);

  return (
    <div className="finance-layout">
      <main className="transactions">
        <header className="page-header">
          <h1 ref={heading} tabIndex={-1}>Transactions</h1>
          <button className="sign-out" type="button" onClick={signOut} disabled={signingOut}>Sign out</button>
        </header>
        {signOutFailed && <p role="alert">Could not sign out. Try again.</p>}
        <div className="transaction-card">
          <div className="transaction-controls">
            <label className="transaction-search">
              <span className="visually-hidden">Search transactions</span>
              <input type="search" value={draft} placeholder="Search transaction"
                onChange={(event) => updateSearch(event.target.value)} />
              <img src={icon('search')} alt="" width="16" height="16" />
            </label>
            <FilterPanel label="Sort by" icon={icon('sort-mobile')} options={sorts} value={criteria.sort}
              open={openPanel === 'sort'} setOpen={(open) => showPanel('sort', open)}
              onSelect={(value) => selectCriterion('sort', value)} />
            <FilterPanel label="Category" icon={icon('filter-mobile')} options={categories} value={criteria.category}
              open={openPanel === 'category'} setOpen={(open) => showPanel('category', open)}
              onSelect={(value) => selectCriterion('category', value)} />
          </div>
          {!current && <p className="transaction-status" role="status">Loading transactions…</p>}
          <div aria-busy={!current}>
            {current?.failed && (
              <div className="transaction-status">
                <p role="alert">Could not load transactions.</p>
                <button type="button" onClick={() => setAttempt(attempt + 1)}>Retry</button>
              </div>
            )}
            {current?.data && (
              current.data.rows.length
                ? <TransactionRows rows={current.data.rows} />
                : <p className="transaction-status" role="status">No transactions match your filters.</p>
            )}
          </div>
          {pageCount > 1 && <Pagination criteria={criteria} page={Math.min(criteria.page, pageCount)}
            pageCount={pageCount} navigate={navigate} />}
        </div>
      </main>
      <FinanceNavigation />
    </div>
  );
}

function TransactionRows({ rows }) {
  return (
    <ul className="transaction-rows" aria-label="Transactions" role="list">
      {rows.map((row) => {
        const avatar = avatars[`../../starter-code/${row.avatar.replace(/^\.\//, '')}`];
        return (
          <li key={row.id} className="transaction-row">
            {avatar && <img className="avatar" src={avatar} alt="" width="32" height="32" />}
            <strong className="transaction-name">{row.name}</strong>
            <span className="transaction-category">{row.category}</span>
            <time dateTime={row.date}>{dates.format(new Date(row.date))}</time>
            <strong className={row.amount > 0 ? 'amount positive' : 'amount'}>{amounts.format(row.amount)}</strong>
          </li>
        );
      })}
    </ul>
  );
}

function Pagination({ criteria, page, pageCount, navigate }) {
  const href = (target) => transactionUrl({ ...criteria, page: target });
  const firstNumber = Math.max(1, Math.min(page - 2, pageCount - 4));
  return (
    <nav className="pagination" aria-label="Transactions pagination">
      <button type="button" className="pagination-step" aria-label="Previous page" aria-disabled={page === 1}
        onClick={() => { if (page > 1) navigate(href(page - 1)); }}>
        <img src={icon('caret-left')} width="16" height="16" alt="" />
      </button>
      <div className="page-numbers">
        {Array.from({ length: Math.min(pageCount, 5) }, (_, offset) => {
          const number = firstNumber + offset;
          return (
            <Link key={number} href={href(number)} aria-current={page === number ? 'page' : undefined}
              aria-label={`Page ${number}`} onClick={(event) => { if (number === page) event.preventDefault(); }}>
              {number}
            </Link>
          );
        })}
      </div>
      <button type="button" className="pagination-step" aria-label="Next page" aria-disabled={page === pageCount}
        onClick={() => { if (page < pageCount) navigate(href(page + 1)); }}>
        <img src={icon('caret-right')} width="16" height="16" alt="" />
      </button>
    </nav>
  );
}

const navItems = [
  ['overview', 'Overview'],
  ['transactions', 'Transactions'],
  ['budgets', 'Budgets'],
  ['pots', 'Pots'],
  ['recurring-bills', 'Recurring Bills'],
];

function FinanceNavigation() {
  return (
    <nav className="finance-navigation" aria-label="Main navigation">
      <ul role="list">
        {navItems.map(([name, label]) => {
          const content = (
            <span className="nav-icon" aria-hidden="true"
              style={{ maskImage: `url("${icon(`nav-${name}`)}")` }} />
          );
          return (
            <li key={name}>
              {name === 'transactions'
                ? <Link href={transactionsPath} aria-current="page" aria-label={label}>{content}</Link>
                : <span role="link" aria-disabled="true" aria-label={label}>{content}</span>}
            </li>
          );
        })}
      </ul>
    </nav>
  );
}
