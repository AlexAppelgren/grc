import {
  Activity,
  ArrowLeftRight,
  CalendarDays,
  CircleUser,
  Dot,
  Ellipsis,
  Eye,
  FileCheck,
  Globe,
  House,
  Inbox,
  Layers,
  List,
  ListChecks,
  MessageCircle,
  PanelLeftClose,
  PanelLeftOpen,
  Search,
  SlidersHorizontal,
  TriangleAlert,
  X,
  type LucideIcon,
} from 'lucide-react';

// Navigation icons keyed by destination id, plus the few controls that share
// them (close, filters, search): lucide's stroke icons on currentColor,
// shadcn/ui's icon set. The current tab of the tab bar shows its icon filled,
// so the state reads in the icon's shape and not in colour alone (WCAG
// 1.4.1). A destination without an icon here gets a quiet dot, so the
// collapsed rail never shows an empty square when the registry adds one. 16px
// in a rail or sheet row, 20px over a tab's label.
const ICONS: Record<string, LucideIcon> = {
  today: House,
  watch: Eye,
  inventory: Layers,
  search: Search,
  ask: MessageCircle,
  roadmap: CalendarDays,
  // Where the organisation falls short.
  gaps: TriangleAlert,
  // What applies: a rule's page with a tick.
  applies: FileCheck,
  // The organisation's own records waiting for a decision.
  'private-records': Inbox,
  // The way across to the other surface.
  'library-console': ArrowLeftRight,
  'back-to-today': ArrowLeftRight,
  'my-work': ListChecks,
  admin: SlidersHorizontal,
  'console-queue': Inbox,
  'console-vocabularies': List,
  'console-sources': Globe,
  'console-system-health': Activity,
  account: CircleUser,
  'sidebar-collapse': PanelLeftClose,
  'sidebar-expand': PanelLeftOpen,
  more: Ellipsis,
  close: X,
  filters: SlidersHorizontal,
};

const SIZE = { row: 'size-4', tab: 'size-5' } as const;

export function NavIcon({ id, size = 'row', solid = false }: { id: string; size?: keyof typeof SIZE; solid?: boolean }) {
  const Icon = ICONS[id] ?? Dot;
  return <Icon aria-hidden="true" data-icon={ICONS[id] === undefined ? 'dot' : id} data-solid={solid ? '' : undefined} fill={solid ? 'currentColor' : 'none'} strokeWidth={1.75} className={`${SIZE[size]} shrink-0`} />;
}
