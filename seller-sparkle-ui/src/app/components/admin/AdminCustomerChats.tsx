import { useEffect, useMemo, useRef, useState } from "react";
import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { TablePagination } from "@/app/components/shared/TablePagination";
import { formatDistanceToNow } from "date-fns";
import {
  ChevronLeft,
  Hash,
  MessageSquare,
  RefreshCw,
  Search,
} from "lucide-react";
import { Link, useSearchParams } from "react-router-dom";
import { toast } from "sonner";
import { chatApi, type ChatSessionApi } from "@/app/services/chatApi";
import { ChatMessageTextarea } from "@/app/components/shared/ChatMessageTextarea";
import { ChatDaySeparator } from "@/app/components/shared/ChatDaySeparator";
import { Badge } from "@/app/components/ui/badge";
import { Button } from "@/app/components/ui/button";
import { Card, CardHeader } from "@/app/components/ui/card";
import { Input } from "@/app/components/ui/input";
import { ScrollArea } from "@/app/components/ui/scroll-area";
import { isSameChatDay } from "@/app/helpers/chatDayLabel";
import { cn } from "@/app/helpers/utils";
import { AdminProfileAvatar, personInitials } from "@/app/components/shared/AdminProfileAvatar";

const SESSIONS_POLL_MS = 10000;
const MESSAGES_POLL_MS = 5000;
const PAGE_SIZE = 8;

export default function AdminCustomerChats() {
  const queryClient = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();
  const sessionFromUrl = searchParams.get("sessionId");
  const [selectedSessionId, setSelectedSessionId] = useState<string | null>(sessionFromUrl);
  const [search, setSearch] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [page, setPage] = useState(1);
  const [manualRefresh, setManualRefresh] = useState(false);
  const [replyText, setReplyText] = useState("");
  const messagesEndRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const t = window.setTimeout(() => {
      setAppliedSearch(search.trim());
      setPage(1);
    }, 350);
    return () => window.clearTimeout(t);
  }, [search]);

  const {
    data: sessionPage,
    isLoading: loadingSessions,
    refetch: refetchSessions,
    isPlaceholderData,
  } = useQuery({
    queryKey: ["admin-customer-chat-session-summaries", page, appliedSearch],
    queryFn: () =>
      chatApi.getAdminSessionSummaries({
        search: appliedSearch,
        page,
        pageSize: PAGE_SIZE,
      }, { quiet: true }),
    placeholderData: keepPreviousData,
    refetchInterval: SESSIONS_POLL_MS,
  });
  const isPageChanging = isPlaceholderData && !loadingSessions;
  const sessions = sessionPage?.items ?? [];
  const totalCount = sessionPage?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));
  const safePage = Math.min(Math.max(1, page), totalPages);

  useEffect(() => {
    if (page > totalPages) setPage(totalPages);
  }, [page, totalPages]);

  const { data: fetchedSession } = useQuery({
    queryKey: ["admin-customer-chat-session", selectedSessionId],
    queryFn: () => chatApi.getAdminSession(selectedSessionId!, { quiet: true }),
    enabled: !!selectedSessionId,
  });

  useEffect(() => {
    if (sessionFromUrl && sessionFromUrl !== selectedSessionId) {
      setSelectedSessionId(sessionFromUrl);
    }
  }, [sessionFromUrl]);

  const selectSession = (sessionId: string | null) => {
    setSelectedSessionId(sessionId);
    if (sessionId) {
      searchParams.set("sessionId", sessionId);
    } else {
      searchParams.delete("sessionId");
    }
    setSearchParams(searchParams, { replace: true });
  };

  const activeSession = useMemo(() => {
    return sessions.find((s) => s.id === selectedSessionId) ?? fetchedSession ?? null;
  }, [sessions, selectedSessionId, fetchedSession]);

  const { data: messages = [], isLoading: loadingMessages } = useQuery({
    queryKey: ["admin-customer-chat-messages", selectedSessionId],
    queryFn: () => chatApi.getAdminMessages(selectedSessionId!),
    enabled: !!selectedSessionId,
    refetchInterval: MESSAGES_POLL_MS,
  });

  useEffect(() => {
    messagesEndRef.current?.scrollIntoView({ behavior: "smooth" });
  }, [messages]);

  // Opening a thread marks customer messages read — refresh badges.
  useEffect(() => {
    if (!selectedSessionId || loadingMessages) return;
    void queryClient.invalidateQueries({ queryKey: ["admin-customer-chat-session-summaries"] });
    void queryClient.invalidateQueries({ queryKey: ["admin-customer-chat-session", selectedSessionId] });
    void queryClient.invalidateQueries({ queryKey: ["admin-customer-chat-unread"] });
  }, [selectedSessionId, loadingMessages, messages.length, queryClient]);

  const sendMut = useMutation({
    mutationFn: (text: string) => chatApi.sendAdminMessage(selectedSessionId!, text),
    onSuccess: () => {
      setReplyText("");
      queryClient.invalidateQueries({
        queryKey: ["admin-customer-chat-messages", selectedSessionId],
      });
      queryClient.invalidateQueries({ queryKey: ["admin-customer-chat-session-summaries"] });
      queryClient.invalidateQueries({ queryKey: ["admin-customer-chat-session", selectedSessionId] });
      queryClient.invalidateQueries({ queryKey: ["admin-customer-chat-unread"] });
    },
    onError: (err: Error) => toast.error(err.message || "Failed to send message."),
  });

  const filteredSessions = sessions;

  const showListOnMobile = !selectedSessionId;
  const showChatOnMobile = !!selectedSessionId;

  return (
    <div className="space-y-4 sm:space-y-6">
      <div
        className={cn(
          "flex items-center justify-between gap-3",
          selectedSessionId && "max-lg:hidden",
        )}
      >
        <div className="min-w-0">
          <h1 className="flex items-start gap-2 text-xl font-extrabold tracking-tight text-foreground sm:items-center sm:gap-3 sm:text-3xl">
            <MessageSquare className="mt-0.5 h-6 w-6 shrink-0 text-primary sm:mt-0 sm:h-8 sm:w-8" />
            <span className="min-w-0 break-words">Customer Order Chats</span>
          </h1>
          <p className="mt-1 hidden font-medium text-muted-foreground sm:block">
            Reply to customer chats started from order details.
          </p>
        </div>
        <Button
          onClick={() => {
            setManualRefresh(true);
            void refetchSessions().finally(() => setManualRefresh(false));
          }}
          variant="outline"
          size="sm"
          className="shrink-0 gap-2 font-bold shadow-sm sm:h-10 sm:px-4"
          disabled={loadingSessions || manualRefresh}
        >
          <RefreshCw className={cn("h-4 w-4", manualRefresh && "animate-spin")} />
          <span className="hidden sm:inline">Refresh</span>
        </Button>
      </div>

      <div className="grid grid-cols-1 gap-5 lg:h-[calc(100vh-220px)] lg:min-h-[560px] lg:grid-cols-12">
        {/* Session list — same card pattern as Vendor Support Center */}
        <Card
          className={cn(
            "flex min-h-0 flex-col overflow-hidden border-border/70 shadow-sm",
            "lg:col-span-5 xl:col-span-4",
            showListOnMobile ? "flex" : "hidden",
            "lg:flex",
            "h-[calc(100dvh-8.75rem)] lg:h-full",
          )}
        >
          <CardHeader className="shrink-0 space-y-3 border-b border-border/70 px-4 py-4">
            <div className="flex items-center justify-between gap-2">
              <p className="text-sm font-semibold text-foreground">Conversations</p>
              <span className="text-xs tabular-nums text-muted-foreground">
                {totalCount}
              </span>
            </div>
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                placeholder="Search customer, order..."
                className="h-10 border-border/60 bg-background pl-9 shadow-none"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
              />
            </div>
          </CardHeader>
          <ScrollArea className="min-h-0 flex-1">
            <div className={cn("space-y-2 p-3 pr-4 transition-opacity duration-200", isPageChanging && "opacity-50")}>
              {loadingSessions ? (
                <div className="min-h-[8rem]" aria-busy="true" aria-label="Loading conversations" />
              ) : filteredSessions.length === 0 ? (
                <div className="flex flex-col items-center justify-center px-6 py-14 text-center text-muted-foreground">
                  <MessageSquare className="mb-3 h-10 w-10 opacity-20" />
                  <p className="text-sm font-semibold text-foreground">No customer chats yet</p>
                  <p className="mt-1 text-xs">
                    Chats appear when customers message from an order.
                  </p>
                </div>
              ) : (
                filteredSessions.map((s) => {
                  const selected = selectedSessionId === s.id;
                  const unread = s.unreadCount ?? 0;
                  return (
                    <button
                      type="button"
                      key={s.id}
                      onClick={() => selectSession(s.id)}
                      className={cn(
                        "w-full min-w-0 rounded-xl border px-3.5 py-3 text-left transition-all",
                        selected
                          ? "border-primary/40 bg-primary/5 shadow-sm ring-1 ring-primary/15"
                          : unread > 0
                            ? "border-primary/25 bg-card hover:border-primary/40 hover:bg-primary/[0.04]"
                            : "border-border/60 bg-card hover:border-border hover:bg-muted/40",
                      )}
                    >
                      <div className="flex items-start justify-between gap-2">
                        <span className="min-w-0 truncate font-mono text-[11px] font-semibold tracking-wide text-sky-600 dark:text-sky-400">
                          {s.orderNumber || "No order"}
                        </span>
                        <div className="flex shrink-0 items-center gap-1.5">
                          {unread > 0 && (
                            <Badge className="h-5 min-w-5 justify-center border-none bg-destructive px-1.5 text-[10px] font-bold text-destructive-foreground">
                              {unread > 9 ? "9+" : unread}
                            </Badge>
                          )}
                          {s.isClosed ? (
                            <Badge
                              variant="outline"
                              className="h-5 border px-1.5 text-[10px] font-semibold uppercase tracking-wide"
                            >
                              Closed
                            </Badge>
                          ) : (
                            <Badge className="h-5 border-none bg-success/10 px-1.5 text-[10px] font-semibold uppercase tracking-wide text-success">
                              Open
                            </Badge>
                          )}
                        </div>
                      </div>

                      <p
                        className={cn(
                          "mt-1.5 line-clamp-2 text-sm leading-snug text-foreground",
                          unread > 0 ? "font-bold" : "font-semibold",
                        )}
                      >
                        {s.subject || "Order chat"}
                      </p>

                      {s.vendorName ? (
                        <p className="mt-1 line-clamp-1 text-xs">
                          <span className="text-muted-foreground">Vendor: </span>
                          <span className="font-medium text-violet-600 dark:text-violet-400">{s.vendorName}</span>
                        </p>
                      ) : null}

                      <div className="mt-2.5 flex items-center justify-between gap-2 border-t border-border/50 pt-2">
                        <div className="flex min-w-0 items-center gap-1.5">
                          <AdminProfileAvatar
                            photoUrl={s.customerProfilePhotoUrl}
                            initials={personInitials(s.customerName)}
                            className="h-6 w-6"
                            fallbackClassName="bg-teal-50 text-[10px] text-teal-700 dark:bg-teal-950/40 dark:text-teal-300"
                          />
                          <span
                            className="truncate text-xs font-medium text-teal-700 dark:text-teal-300"
                            title={s.customerName}
                          >
                            {s.customerName}
                          </span>
                        </div>
                        <span className="shrink-0 text-[11px] font-medium text-muted-foreground">
                          {formatDistanceToNow(new Date(s.lastMessageAt), { addSuffix: true })}
                        </span>
                      </div>
                    </button>
                  );
                })
              )}
            </div>
            {totalCount > 0 ? (
              <div className="border-t border-border/70 px-3 py-2">
                <TablePagination
                  page={safePage}
                  pageSize={PAGE_SIZE}
                  total={totalCount}
                  onPageChange={setPage}
                  label="conversations"
                />
              </div>
            ) : null}
          </ScrollArea>
        </Card>

        {/* Conversation — replaces list on mobile when a session is selected */}
        <Card
          className={cn(
            "flex min-h-0 flex-col overflow-hidden border-border/70 bg-secondary/15 shadow-sm",
            "lg:col-span-7 xl:col-span-8",
            showChatOnMobile ? "flex h-[calc(100dvh-5rem)] lg:h-full" : "hidden",
            "lg:flex lg:h-full",
            !activeSession && "items-center justify-center p-8 text-center sm:p-12",
          )}
        >
          {!activeSession ? (
            <div className="hidden text-muted-foreground lg:block">
              <MessageSquare className="mx-auto mb-4 h-16 w-16 opacity-10" />
              <p className="text-lg font-bold">Select a conversation</p>
              <p className="text-sm">Choose a customer order chat from the left to reply.</p>
            </div>
          ) : (
            <>
              <div className="relative z-10 flex shrink-0 flex-col gap-3 border-b border-border bg-card px-3 py-4 shadow-sm sm:flex-row sm:items-center sm:justify-between sm:px-6 sm:py-5">
                <div className="flex min-w-0 flex-1 items-start gap-3">
                  <button
                    type="button"
                    onClick={() => selectSession(null)}
                    aria-label="Back to chat list"
                    className="group mt-0.5 flex h-8 w-8 shrink-0 items-center justify-center rounded-xl border border-border/80 bg-card text-foreground shadow-2xs transition-all duration-200 hover:border-primary/40 hover:bg-accent active:scale-95 lg:hidden"
                  >
                    <ChevronLeft className="h-4 w-4 transition-transform group-hover:-translate-x-0.5" strokeWidth={2.2} />
                  </button>
                  <AdminProfileAvatar
                    photoUrl={activeSession.customerProfilePhotoUrl}
                    initials={personInitials(activeSession.customerName)}
                    className="hidden h-12 w-12 sm:flex"
                    fallbackClassName="bg-primary/10 text-primary"
                  />
                  <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <h2 className="min-w-0 break-words text-base font-extrabold tracking-tight text-teal-700 dark:text-teal-300 sm:text-lg">
                        {activeSession.customerName}
                      </h2>
                      {activeSession.isClosed ? (
                        <Badge variant="outline" className="text-[10px] uppercase">
                          Closed
                        </Badge>
                      ) : (
                        <Badge className="border-none bg-success/10 text-[10px] uppercase text-success">
                          Open
                        </Badge>
                      )}
                    </div>
                    <div className="mt-1.5 flex flex-wrap items-center gap-2">
                      {activeSession.orderNumber && (
                        <Badge
                          variant="outline"
                          className="max-w-full whitespace-normal break-all border-sky-200 bg-sky-50 font-mono text-[10px] leading-snug text-sky-700 dark:border-sky-800 dark:bg-sky-950/40 dark:text-sky-300"
                        >
                          <Hash className="mr-1 inline h-3 w-3 shrink-0" />
                          {activeSession.orderNumber}
                        </Badge>
                      )}
                      {activeSession.orderId && (
                        <Button variant="outline" size="sm" className="h-7 shrink-0 text-xs" asChild>
                          <Link to={`/admin/orders/${activeSession.orderId}`}>View order</Link>
                        </Button>
                      )}
                    </div>
                  </div>
                </div>
              </div>

              {(activeSession.subject || activeSession.vendorName) && (
                <div className="shrink-0 space-y-1 border-b bg-primary/5 px-3 py-2.5 sm:px-6">
                  {activeSession.subject ? (
                    <p className="break-words text-xs font-semibold leading-snug text-primary">
                      {activeSession.subject}
                    </p>
                  ) : null}
                  {activeSession.vendorName ? (
                    <p className="break-words text-xs leading-snug">
                      <span className="text-muted-foreground">Vendor: </span>
                      <span className="font-medium text-violet-600 dark:text-violet-400">
                        {activeSession.vendorName}
                      </span>
                    </p>
                  ) : null}
                </div>
              )}

              <ScrollArea className="min-h-0 flex-1">
                <div className="space-y-6 p-3 sm:p-6">
                  {loadingMessages ? (
                    <div className="min-h-[8rem]" aria-busy="true" aria-label="Loading messages" />
                  ) : messages.length === 0 ? (
                    <p className="py-12 text-center text-sm text-muted-foreground">
                      No messages yet. Reply to start helping this customer.
                    </p>
                  ) : (
                    messages.map((msg, index) => {
                      const isAdmin = msg.senderType === "Admin";
                      const prev = index > 0 ? messages[index - 1] : null;
                      const showDay = !prev || !isSameChatDay(prev.sentAt, msg.sentAt);
                      return (
                        <div key={msg.id} className="flex flex-col gap-2">
                          {showDay && <ChatDaySeparator date={msg.sentAt} />}
                          <div
                            className={cn(
                              "flex max-w-[88%] flex-col sm:max-w-[75%]",
                              isAdmin ? "ml-auto items-end" : "mr-auto items-start",
                            )}
                          >
                            <div className="mb-1 flex items-center gap-2 px-1">
                              <span className="text-[10px] font-bold uppercase tracking-widest text-muted-foreground">
                                {isAdmin ? "Support Team" : "Customer"}
                              </span>
                              <span className="text-[9px] font-medium text-slate-400">
                                {new Date(msg.sentAt).toLocaleTimeString([], {
                                  hour: "2-digit",
                                  minute: "2-digit",
                                })}
                              </span>
                            </div>
                            <div
                              className={cn(
                                "whitespace-pre-wrap rounded-2xl px-5 py-3 text-[14px] leading-relaxed shadow-sm",
                                isAdmin
                                  ? "rounded-tr-none bg-primary text-primary-foreground shadow-primary/10"
                                  : "rounded-tl-none border bg-card text-foreground",
                              )}
                            >
                              {msg.messageText}
                            </div>
                          </div>
                        </div>
                      );
                    })
                  )}
                  <div ref={messagesEndRef} />
                </div>
              </ScrollArea>

              <div className="shrink-0 border-t bg-card p-3 sm:p-4">
                <form
                  onSubmit={(e) => {
                    e.preventDefault();
                    if (!replyText.trim() || sendMut.isPending || activeSession.isClosed) return;
                    sendMut.mutate(replyText.trim());
                  }}
                  className="flex items-end gap-2"
                >
                  <ChatMessageTextarea
                    placeholder={
                      activeSession.isClosed
                        ? "This chat is closed"
                        : "Type a reply..."
                    }
                    value={replyText}
                    onChange={setReplyText}
                    onSubmit={() => {
                      if (!replyText.trim() || sendMut.isPending || activeSession.isClosed) return;
                      sendMut.mutate(replyText.trim());
                    }}
                    submitDisabled={sendMut.isPending || activeSession.isClosed}
                    disabled={sendMut.isPending || activeSession.isClosed}
                    className="min-w-0 flex-1"
                  />
                  <Button
                    type="submit"
                    size="sm"
                    className="shrink-0"
                    disabled={sendMut.isPending || !replyText.trim() || activeSession.isClosed}
                  >
                    {sendMut.isPending ? "Sending..." : "Send"}
                  </Button>
                </form>
              </div>
            </>
          )}
        </Card>
      </div>
    </div>
  );
}
