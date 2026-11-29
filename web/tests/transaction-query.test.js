import assert from 'node:assert/strict';
import { test } from 'node:test';
import { readTransactionQuery, transactionQuery, transactionUrl } from '../src/transaction-query.js';

test('a filtered Transactions URL round-trips search, category, sort and page', () => {
  const criteria = { search: 'A+B & C', category: 'Dining Out', sort: 'highest', page: 2 };
  const query = transactionQuery(criteria);
  assert.equal(transactionUrl(criteria), '/transactions?search=A%2BB+%26+C&category=Dining+Out&sort=highest&page=2');
  assert.deepEqual(readTransactionQuery(query), criteria);
});

test('a budget link can set a category by itself', () => {
  assert.deepEqual(readTransactionQuery('category=entertainment'), {
    search: '', category: 'Entertainment', sort: 'latest', page: 1,
  });
});

test('unknown criteria and invalid page values resolve to defaults', () => {
  for (const page of ['0', '-1', 'abc', '2.5', '999999999999999999999']) {
    assert.equal(transactionUrl(readTransactionQuery(`category=unknown&sort=unknown&page=${page}`)), '/transactions');
  }
});
