import { useMemo, useState } from "react";

type Message = {
  id: string;
  conversationId: string;
  authorId: string;
  author: string;
  body: string;
  clientNonce: string;
  cursor: number;
  status: "pending" | "sent";
};

const initialMessages: Message[] = [
  { id: "m-1", conversationId: "product", authorId: "ada", author: "Ada", body: "Kickoff notes are in the wiki.", clientNonce: "seed-1", cursor: 1001, status: "sent" },
  { id: "m-2", conversationId: "product", authorId: "grace", author: "Grace", body: "Socket lifecycle is documented.", clientNonce: "seed-2", cursor: 1002, status: "sent" },
  { id: "m-3", conversationId: "product", authorId: "katherine", author: "Katherine", body: "Unread counts reconcile after mark-read.", clientNonce: "seed-3", cursor: 1003, status: "sent" }
];

export default function App() {
  const [messages, setMessages] = useState(initialMessages);
  const [draft, setDraft] = useState("");
  const [readCursor, setReadCursor] = useState(1001);
  const [typing, setTyping] = useState(false);

  const unread = useMemo(() => messages.filter((message) => message.cursor > readCursor && message.authorId !== "ada").length, [messages, readCursor]);

  function sendMessage() {
    if (!draft.trim()) return;

    const clientNonce = crypto.randomUUID();
    const optimistic: Message = {
      id: `client-${clientNonce}`,
      conversationId: "product",
      authorId: "ada",
      author: "Ada",
      body: draft.trim(),
      clientNonce,
      cursor: Math.max(...messages.map((message) => message.cursor)) + 0.1,
      status: "pending"
    };

    setMessages((current) => [...current, optimistic]);
    setDraft("");

    window.setTimeout(() => {
      setMessages((current) =>
        current.map((message) =>
          message.clientNonce === clientNonce
            ? { ...message, id: `m-${Date.now()}`, cursor: Math.floor(Date.now() / 100), status: "sent" }
            : message
        )
      );
    }, 600);
  }

  return (
    <main className="chat-shell">
      <aside className="sidebar">
        <h1>Team Chat</h1>
        <button className="channel active"># product <strong>{unread}</strong></button>
        <button className="channel">Ada + Grace</button>
        <div className="presence">
          <span className="dot" /> 3 online
        </div>
      </aside>

      <section className="conversation">
        <header>
          <div>
            <h2># product</h2>
            <p>Cursor pagination, presence, and optimistic delivery states.</p>
          </div>
          <button onClick={() => setReadCursor(Math.max(...messages.map((message) => message.cursor)))}>Mark read</button>
        </header>

        <div className="message-list">
          {messages.map((message) => (
            <article key={message.id} className={message.status}>
              <strong>{message.author}</strong>
              <p>{message.body}</p>
              <span>{message.status === "pending" ? "Sending..." : `Cursor ${Math.floor(message.cursor)}`}</span>
            </article>
          ))}
        </div>

        {typing && <p className="typing">Grace is typing...</p>}

        <footer>
          <input
            value={draft}
            onBlur={() => setTyping(false)}
            onChange={(event) => {
              setDraft(event.target.value);
              setTyping(event.target.value.length > 0);
            }}
            onKeyDown={(event) => event.key === "Enter" && sendMessage()}
            placeholder="Message #product"
          />
          <button onClick={sendMessage}>Send</button>
        </footer>
      </section>
    </main>
  );
}
