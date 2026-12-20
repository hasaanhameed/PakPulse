"use client";

import { useState } from "react";

import { cancelCollection, createTopic, saveTopic, startCollection } from "@/app/actions";
import { formatDateTime, formatNumber } from "@/lib/format";
import { ACCOUNT_CATEGORY_LABEL, KEYWORD_LANGUAGES, LANGUAGE_LABEL } from "@/lib/labels";
import type { KeyAccount, KeywordLanguage, Topic } from "@/lib/types";
import { PipelineProgress } from "./PipelineProgress";
import styles from "./topic.module.css";

const KEYWORD_HINT: Record<KeywordLanguage, string> = {
  en: "e.g. fuel levy",
  ur: "مثلاً پیٹرول",
  roman_ur: "e.g. petrol mehnga",
};

function KeywordColumn({
  language,
  words,
  onChange,
}: {
  language: KeywordLanguage;
  words: string[];
  onChange: (next: string[]) => void;
}) {
  const [draft, setDraft] = useState("");
  const isUrdu = language === "ur";

  const add = () => {
    const w = draft.trim();
    if (w && !words.includes(w)) onChange([...words, w]);
    setDraft("");
  };

  return (
    <div className={styles.keywordColumn}>
      <h3 className={styles.columnTitle}>
        {LANGUAGE_LABEL[language]} <span className="muted tabular">{words.length}</span>
      </h3>
      <ul className={styles.keywords} dir={isUrdu ? "rtl" : undefined}>
        {words.map((w) => (
          <li key={w} className={styles.keyword} lang={isUrdu ? "ur" : undefined}>
            <span>{w}</span>
            <button
              type="button"
              className={styles.remove}
              aria-label={`Remove ${w}`}
              onClick={() => onChange(words.filter((x) => x !== w))}
            >
              ×
            </button>
          </li>
        ))}
      </ul>
      <div className={styles.addRow}>
        <input
          className="input"
          value={draft}
          dir={isUrdu ? "rtl" : undefined}
          lang={isUrdu ? "ur" : undefined}
          placeholder={KEYWORD_HINT[language]}
          aria-label={`Add ${LANGUAGE_LABEL[language]} keyword`}
          onChange={(e) => setDraft(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") {
              e.preventDefault();
              add();
            }
          }}
        />
        <button type="button" className="btn" onClick={add} disabled={!draft.trim()}>
          Add
        </button>
      </div>
    </div>
  );
}

type CollectState = "idle" | "confirm" | "starting" | "failed";
type SaveState = "clean" | "unsaved" | "saving" | "saved" | "failed";

const NO_KEYWORDS: Record<KeywordLanguage, string[]> = { en: [], ur: [], roman_ur: [] };

// The posts slider: 100 to 1000 in steps of 50.
const MIN_POSTS = 100;
const MAX_POSTS = 1000;
const POSTS_STEP = 50;
const toSliderValue = (n: number) =>
  Math.min(MAX_POSTS, Math.max(MIN_POSTS, Math.round(n / POSTS_STEP) * POSTS_STEP));

/**
 * The Topic setup page's client part. It holds the posts-to-fetch choice above the form, so the choice survives the
 * form being rebuilt (key) when a new topic is created or another topic is picked.
 */
export function TopicSetup({ topic }: { topic: Topic }) {
  const [postsWanted, setPostsWanted] = useState(() => toSliderValue(topic.collection.defaultPosts));
  // key: a different topic (picked in the sidebar, or just created) gets a fresh form.
  return <TopicForm key={topic.id} topic={topic} postsWanted={postsWanted} onPostsWanted={setPostsWanted} />;
}

function TopicForm({
  topic,
  postsWanted,
  onPostsWanted,
}: {
  topic: Topic;
  postsWanted: number;
  onPostsWanted: (n: number) => void;
}) {
  // "new": the form is cleared and saving creates a separate topic; the selected topic is left as it is.
  const [isNew, setIsNew] = useState(false);
  const [name, setName] = useState(topic.name);
  const [description, setDescription] = useState(topic.description);
  const [keywords, setKeywords] = useState(topic.keywords);
  const [accounts, setAccounts] = useState<KeyAccount[]>(topic.accounts);
  const [newAccount, setNewAccount] = useState<KeyAccount>({ platform: "x", handle: "", category: "news" });
  const [save, setSave] = useState<SaveState>("clean");
  const [collect, setCollect] = useState<CollectState>("idle");
  const [error, setError] = useState<string | undefined>();
  const [cancelling, setCancelling] = useState(false);
  const pipelineState = topic.pipeline?.state ?? "idle";
  const running = pipelineState !== "idle";
  // One round asks X once per keyword and account, and each search returns at most postsPerSearch posts.
  // The slider counts the form's keywords (as typed); "Collect now" uses the saved ones.
  const perSearch = topic.collection.postsPerSearch;
  const formSearches = KEYWORD_LANGUAGES.reduce((a, l) => a + keywords[l].length, 0) + accounts.length;
  const savedSearches = KEYWORD_LANGUAGES.reduce((a, l) => a + topic.keywords[l].length, 0) + topic.accounts.length;

  const keywordCount = KEYWORD_LANGUAGES.reduce((a, l) => a + keywords[l].length, 0);
  const touch = () => setSave("unsaved");

  const cancelRun = async () => {
    setCancelling(true);
    const result = await cancelCollection(topic.id);
    if (!result.ok) {
      setError(result.message);
      setCancelling(false);
    }
  };

  const runCollection = async () => {
    setCancelling(false);   // a new run: forget an earlier run's cancel
    setCollect("starting");
    const result = await startCollection(topic.id, postsWanted);
    setError(result.message);
    setCollect(result.ok ? "idle" : "failed");
  };

  const fill = (from: { name: string; description: string; keywords: Record<KeywordLanguage, string[]>; accounts: KeyAccount[] }) => {
    setName(from.name);
    setDescription(from.description);
    setKeywords(from.keywords);
    setAccounts(from.accounts);
    setSave("clean");
    setError(undefined);
  };

  const startNew = () => {
    fill({ name: "", description: "", keywords: NO_KEYWORDS, accounts: [] });
    setIsNew(true);
  };

  const cancelNew = () => {
    fill(topic);
    setIsNew(false);
  };

  const addAccount = () => {
    const handle = newAccount.handle.trim();
    if (!handle) return;
    const normalised = handle.startsWith("@") ? handle : `@${handle}`;
    if (accounts.some((a) => a.platform === newAccount.platform && a.handle === normalised)) return;
    setAccounts([...accounts, { ...newAccount, handle: normalised }]);
    setNewAccount({ ...newAccount, handle: "" });
    touch();
  };

  return (
    <div className={styles.layout}>
      <form
        className={styles.form}
        onSubmit={async (e) => {
          e.preventDefault();
          setSave("saving");
          const input = { name, description, keywords, accounts };
          // Creating switches the dashboard to the new topic; the page then shows it in a fresh form.
          const result = isNew ? await createTopic(input) : await saveTopic(topic.id, input);
          setError(result.message);
          setSave(result.ok ? "saved" : "failed");
        }}
      >
        <section className={`panel ${styles.section}`} aria-labelledby="details-title">
          <div className={styles.titleRow}>
            <div className={styles.sectionHead}>
              <h2 id="details-title" className="section-title">
                {isNew ? "New topic" : "Topic"}
              </h2>
              {isNew && (
                <p className="section-note">
                  Saving creates a separate topic. <strong>{topic.name}</strong> stays as it is.
                </p>
              )}
            </div>
            {isNew ? (
              <button type="button" className="btn btn-quiet" onClick={cancelNew}>
                Cancel
              </button>
            ) : (
              <button type="button" className="btn" onClick={startNew}>
                New topic
              </button>
            )}
          </div>
          <label>
            <span className="field-label">Name</span>
            <input
              className="input"
              value={name}
              onChange={(e) => {
                setName(e.target.value);
                touch();
              }}
              required
            />
          </label>
          <label>
            <span className="field-label">What analysts should know about it</span>
            <textarea
              className="textarea"
              rows={2}
              value={description}
              onChange={(e) => {
                setDescription(e.target.value);
                touch();
              }}
            />
          </label>
        </section>

        <section className={`panel ${styles.section}`} aria-labelledby="keywords-title">
          <div className={styles.sectionHead}>
            <h2 id="keywords-title" className="section-title">
              Keywords
            </h2>
            <p className="section-note">
              <span className="tabular">{keywordCount}</span> keywords. The prototype plan is about 10.
            </p>
          </div>
          <div className={styles.keywordGrid}>
            {KEYWORD_LANGUAGES.map((l) => (
              <KeywordColumn
                key={l}
                language={l}
                words={keywords[l]}
                onChange={(next) => {
                  setKeywords({ ...keywords, [l]: next });
                  touch();
                }}
              />
            ))}
          </div>
        </section>

        <section className={`panel ${styles.section}`} aria-labelledby="accounts-title">
          <div className={styles.sectionHead}>
            <h2 id="accounts-title" className="section-title">
              Key accounts
            </h2>
            <p className="section-note">
              X accounts of official handles, news outlets and analysts whose posts are collected. Accounts are a
              collection source only. PakPulse reports on narratives, never on individual people.
            </p>
          </div>
          <div className={styles.tableScroll}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th scope="col">Handle</th>
                  <th scope="col">Type</th>
                  <th scope="col">
                    <span className="visually-hidden">Actions</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {accounts.map((a) => (
                  <tr key={`${a.platform}${a.handle}`}>
                    <td className={styles.handle}>{a.handle}</td>
                    <td>{ACCOUNT_CATEGORY_LABEL[a.category]}</td>
                    <td className={styles.rowAction}>
                      <button
                        type="button"
                        className="btn btn-quiet"
                        onClick={() => {
                          setAccounts(accounts.filter((x) => x !== a));
                          touch();
                        }}
                      >
                        Remove
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className={styles.accountAdd}>
            <label className={styles.grow}>
              <span className="field-label">Handle</span>
              <input
                className="input"
                placeholder="@handle"
                value={newAccount.handle}
                onChange={(e) => setNewAccount({ ...newAccount, handle: e.target.value })}
                onKeyDown={(e) => {
                  if (e.key === "Enter") {
                    e.preventDefault();
                    addAccount();
                  }
                }}
              />
            </label>
            <label>
              <span className="field-label">Type</span>
              <select
                className="select"
                value={newAccount.category}
                onChange={(e) =>
                  setNewAccount({ ...newAccount, category: e.target.value as KeyAccount["category"] })
                }
              >
                {(Object.keys(ACCOUNT_CATEGORY_LABEL) as KeyAccount["category"][]).map((c) => (
                  <option key={c} value={c}>
                    {ACCOUNT_CATEGORY_LABEL[c]}
                  </option>
                ))}
              </select>
            </label>
            <button type="button" className="btn" onClick={addAccount} disabled={!newAccount.handle.trim()}>
              Add account
            </button>
          </div>
        </section>

        <section className={`panel ${styles.section}`} aria-labelledby="posts-title">
          <div className={styles.postsSlider}>
            <div className={styles.sliderLabel}>
              <h2 id="posts-title" className="section-title">
                <label htmlFor="posts-wanted">Posts to fetch</label>
              </h2>
              <span className="tabular">{formatNumber(postsWanted)}</span>
            </div>
            <input
              id="posts-wanted"
              type="range"
              className={styles.slider}
              min={MIN_POSTS}
              max={MAX_POSTS}
              step={POSTS_STEP}
              value={postsWanted}
              onChange={(e) => onPostsWanted(Number(e.target.value))}
            />
            <div className={`${styles.sliderEnds} tabular`} aria-hidden="true">
              <span>{MIN_POSTS}</span>
              <span>{formatNumber(MAX_POSTS)}</span>
            </div>
            <p className="section-note">
              {formSearches === 0
                ? `Add keywords: each keyword or account brings up to ${perSearch} posts a round.`
                : postsWanted > formSearches * perSearch
                  ? `With ${formSearches} keywords and accounts, one round brings at most about ${formatNumber(formSearches * perSearch)} posts (${perSearch} per search). Add keywords, or run more rounds, to get more.`
                  : `Each "Collect now" round fetches up to ${formatNumber(postsWanted)} posts. Fewer come back if X has fewer recent posts.`}
            </p>
          </div>
        </section>

        <div className={styles.saveBar}>
          <button type="submit" className="btn btn-primary" disabled={save === "saving"}>
            {save === "saving" ? "Saving…" : isNew ? "Create topic" : "Save topic"}
          </button>
          <p className="section-note" role="status">
            {save === "saved"
              ? "Saved. The next collection round uses these keywords and accounts."
              : save === "failed"
                ? `Not saved: ${error}`
                : save === "clean"
                  ? isNew
                    ? "Fill in the name and keywords, then create the topic."
                    : "No unsaved changes."
                  : "Changes are not saved yet."}
          </p>
        </div>
      </form>

      <aside className={`panel ${styles.collection}`} aria-labelledby="collection-title">
        <h2 id="collection-title" className="section-title">
          Collection
        </h2>
        {isNew ? (
          <p className="section-note">Create the topic first, then collect its posts here.</p>
        ) : (
          <>
            <p className="section-note">
              The prototype collects in a few rounds, then reuses the saved data for every demo.
            </p>
            <ol className={styles.snapshots}>
              {topic.snapshots.map((s) => (
                <li key={s.id} className={styles.snapshot}>
                  <div className={styles.snapshotHead}>
                    <span className={styles.snapshotName}>{s.label}</span>
                    <span className="tabular">{formatNumber(s.posts)} posts</span>
                  </div>
                  <p className="section-note tabular">
                    {formatDateTime(s.collectedAt)}
                  </p>
                </li>
              ))}
            </ol>

            {topic.pipeline && <PipelineProgress pipeline={topic.pipeline} />}

            {collect === "idle" && (
              <button type="button" className="btn" onClick={() => setCollect("confirm")} disabled={running}>
                {pipelineState === "queued" ? "Waiting to start…" : running ? "Collection running…" : "Collect now"}
              </button>
            )}
            {running && (
              <button
                type="button"
                className="btn btn-quiet"
                onClick={cancelRun}
                disabled={cancelling || pipelineState === "cancelling"}
              >
                {cancelling || pipelineState === "cancelling"
                  ? "Cancelling…"
                  : pipelineState === "queued"
                    ? "Remove from queue"
                    : "Cancel run"}
              </button>
            )}
            {collect === "confirm" && (
              <div className={styles.confirm}>
                <p>
                  <strong>Collect up to {formatNumber(Math.min(postsWanted, savedSearches * perSearch))} posts?</strong> It uses paid data
                  and AI credits. Demos should reuse the saved rounds instead.
                </p>
                <div className={styles.confirmActions}>
                  <button type="button" className="btn btn-primary" onClick={runCollection}>
                    Yes, collect
                  </button>
                  <button type="button" className="btn btn-quiet" onClick={() => setCollect("idle")}>
                    Cancel
                  </button>
                </div>
              </div>
            )}
            {collect === "starting" && <p className="section-note" role="status">Starting…</p>}
            {collect === "failed" && (
              <div className={styles.error} role="alert">
                <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true" className={styles.errorIcon}>
                  <path d="M8 1.5 15 14H1L8 1.5Z" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinejoin="round" />
                  <path d="M8 6v4" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" />
                  <circle cx="8" cy="12" r="0.9" fill="currentColor" />
                </svg>
                <div>
                  <p className={styles.errorTitle}>Collection did not start</p>
                  <p>{error ?? "Nothing was collected and nothing was spent."}</p>
                  <button type="button" className="btn btn-quiet" onClick={() => setCollect("idle")}>
                    Dismiss
                  </button>
                </div>
              </div>
            )}
          </>
        )}
      </aside>
    </div>
  );
}
