import { createContext, useContext, useState, type ReactNode } from "react";

export type ActorRole = "Viewer" | "Operator" | "Approver" | "Publisher" | "Admin";

export interface ActorIdentity {
  actorId: string;
  actorRole: ActorRole;
}

interface ActorContextValue {
  identity: ActorIdentity;
  setIdentity: (next: ActorIdentity) => void;
}

const STORAGE_KEY = "tenantforge.actor";

const DEFAULT_IDENTITY: ActorIdentity = {
  actorId: "operator-web",
  actorRole: "Admin",
};

function loadStoredIdentity(): ActorIdentity {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (!raw) return DEFAULT_IDENTITY;
    const parsed = JSON.parse(raw) as Partial<ActorIdentity>;
    if (parsed.actorId && parsed.actorRole) {
      return { actorId: parsed.actorId, actorRole: parsed.actorRole };
    }
  } catch {
    // Ignore invalid storage
  }
  return DEFAULT_IDENTITY;
}

const ActorContext = createContext<ActorContextValue | null>(null);

export function ActorProvider({ children }: { children: ReactNode }) {
  const [identity, setIdentityState] = useState<ActorIdentity>(loadStoredIdentity);

  const setIdentity = (next: ActorIdentity) => {
    setIdentityState(next);
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(next));
    } catch {
      // Ignore storage quota errors
    }
  };

  return (
    <ActorContext.Provider value={{ identity, setIdentity }}>{children}</ActorContext.Provider>
  );
}

export function useActorContext(): ActorContextValue {
  const ctx = useContext(ActorContext);
  if (!ctx) {
    throw new Error("useActorContext must be used inside ActorProvider");
  }
  return ctx;
}
