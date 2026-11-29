import React, { useCallback, useEffect, useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { Link, Redirect, Route, Switch, useLocation } from 'wouter';
import { useHistoryState } from 'wouter/use-browser-location';
import { submitAuth } from './auth-api.js';
import { Transactions } from './Transactions.jsx';
import { transactionsPath } from './transaction-query.js';
import './styles.css';

function App() {
  const [path, navigate] = useLocation();
  const notice = useHistoryState()?.notice;
  const heading = useRef(null);

  useEffect(() => {
    heading.current?.focus();
  }, [path]);

  const signedOut = useCallback((expired) => navigate('/login', {
    replace: true,
    state: { notice: expired ? 'Your session ended. Sign in to continue.' : '' },
  }), [navigate]);

  return (
    <Switch>
      <Route path="/signup">
        <AuthPage heading={heading} signup onSuccess={() => navigate('/login', {
          replace: true,
          state: { notice: 'Account created. Sign in to continue.' },
        })} />
      </Route>
      <Route path="/login">
        <AuthPage heading={heading} notice={notice}
          onSuccess={() => navigate(transactionsPath, { replace: true })} />
      </Route>
      <Route path={transactionsPath}>
        <Transactions heading={heading} onSignedOut={signedOut} />
      </Route>
      <Route><Redirect to={transactionsPath} replace /></Route>
    </Switch>
  );
}

function AuthPage({ heading, signup = false, notice, onSuccess }) {
  return (
    <main className="auth">
      <h1 ref={heading} tabIndex={-1}>{signup ? 'Create account' : 'Sign in'}</h1>
      {notice && <p role="status">{notice}</p>}
      <AuthForm key={signup ? 'signup' : 'login'} signup={signup} onSuccess={onSuccess} />
      <p>
        <Link href={signup ? '/login' : '/signup'}>
          {signup ? 'Sign in to an existing account' : 'Create an account'}
        </Link>
      </p>
    </main>
  );
}

function AuthForm({ signup, onSuccess }) {
  const [pending, setPending] = useState(false);
  const [fields, setFields] = useState({});
  const [message, setMessage] = useState('');
  const email = useRef(null);
  const password = useRef(null);
  const request = useRef(null);

  useEffect(() => () => request.current?.abort(), []);
  useEffect(() => {
    if (fields.email) {
      email.current.focus();
    } else if (fields.password) {
      password.current.focus();
    }
  }, [fields]);

  async function submit(event) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const controller = new AbortController();
    request.current = controller;
    setPending(true);
    setFields({});
    setMessage('');

    try {
      const response = await submitAuth(signup ? 'signup' : 'login', {
        email: form.get('email'),
        password: form.get('password'),
      }, controller.signal);
      if (controller.signal.aborted) return;

      if (response.ok) {
        onSuccess();
      } else if (response.status === 401) {
        setMessage('The email or password could not be verified.');
      } else if (response.status === 409) {
        setFields({ email: ['An account already uses this email address.'] });
      } else if (response.status === 400 || response.status === 503) {
        const problem = await response.json();
        if (controller.signal.aborted) return;
        if (problem.errors) {
          setFields(problem.errors);
        } else {
          setMessage(problem.detail || 'Check the form and try again.');
        }
      } else {
        setMessage('The request failed. Try again.');
      }
    } catch {
      if (!controller.signal.aborted) {
        setMessage('Could not complete the request. Try again.');
      }
    } finally {
      if (!controller.signal.aborted) {
        setPending(false);
      }
    }
  }

  return (
    <form onSubmit={submit} aria-busy={pending}>
      <p>
        <label htmlFor="email">Email</label><br />
        <input
          ref={email}
          id="email"
          name="email"
          type="email"
          autoComplete="username"
          maxLength={256}
          required
          aria-invalid={Boolean(fields.email)}
          aria-describedby={fields.email ? 'email-error' : undefined}
        />
      </p>
      {fields.email && <p id="email-error">{fields.email.join(' ')}</p>}
      <p>
        <label htmlFor="password">Password</label><br />
        <input
          ref={password}
          id="password"
          name="password"
          type="password"
          autoComplete={signup ? 'new-password' : 'current-password'}
          maxLength={128}
          required
          aria-invalid={Boolean(fields.password)}
          aria-describedby={fields.password ? 'password-error' : undefined}
        />
      </p>
      {fields.password && <p id="password-error">{fields.password.join(' ')}</p>}
      {message && <p role="alert">{message}</p>}
      <button type="submit" disabled={pending}>
        {signup ? 'Create account' : 'Sign in'}
      </button>
    </form>
  );
}

createRoot(document.getElementById('root')).render(<App />);
