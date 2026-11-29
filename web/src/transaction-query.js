export const transactionsPath = '/transactions';
export const pageSize = 10;

export const sorts = [
  ['latest', 'Latest'],
  ['oldest', 'Oldest'],
  ['a-to-z', 'A to Z'],
  ['z-to-a', 'Z to A'],
  ['highest', 'Highest'],
  ['lowest', 'Lowest'],
];

export const categories = [
  ['', 'All Transactions'],
  ...['Entertainment', 'Bills', 'Groceries', 'Dining Out', 'Transportation',
    'Personal Care', 'Education', 'Lifestyle', 'Shopping', 'General'].map((name) => [name, name]),
];

export function readTransactionQuery(query) {
  const params = new URLSearchParams(query);
  const category = params.get('category')?.toLowerCase();
  const sort = params.get('sort')?.toLowerCase();
  const page = Number(params.get('page'));

  return {
    search: params.get('search')?.trim() ?? '',
    category: categories.find(([value]) => value.toLowerCase() === category)?.[0] ?? '',
    sort: sorts.find(([value]) => value === sort)?.[0] ?? 'latest',
    page: Number.isSafeInteger(page) && page > 0 ? page : 1,
  };
}

export function transactionQuery({ search, category, sort, page }) {
  const params = new URLSearchParams();
  if (search) params.set('search', search);
  if (category) params.set('category', category);
  if (sort !== 'latest') params.set('sort', sort);
  if (page > 1) params.set('page', page);
  return params.size ? `?${params}` : '';
}

export function transactionUrl(criteria) {
  return transactionsPath + transactionQuery(criteria);
}
