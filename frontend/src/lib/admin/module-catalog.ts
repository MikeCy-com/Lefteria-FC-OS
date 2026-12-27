import type { WebAdminSession } from './controller.ts';
import { canOperateFootVers, hasAdminPermission } from './permissions.ts';
import { canReadPosSiteSales } from './admin-inbox.ts';
import { canReadClub } from './club-controller.ts';
import { canViewFirstTeamTrials } from './trials-access.ts';
import { trainingHubOrganizations } from './hub-workspace-access.ts';

type AdminUser = WebAdminSession['user'];
export type AdminSectionId = 'marketing' | 'education' | 'app' | 'crm' | 'pos' | 'finance' | 'football' | 'operations';
export interface AdminModule {
  id: string; name: string; description: string;
  status: 'live' | 'planned';
  href?: '/admin/footvers' | '/admin/drills' | '/admin/club' | '/admin/news' | '/admin/website-pages' | '/admin/media' | '/admin/sponsors' | '/admin/trials' | '/admin/pos' | '/admin/groups' | '/admin/announcements' | '/admin/communications' | '/admin/onboarding' | '/admin/leads' | '/admin/referrals' | '/admin/campaigns' | '/admin/marketing/contact-inbox' | '/admin/finance' | '/admin/attendance' | '/admin/evaluations' | '/admin/documents' | '/admin/hub' | '/admin/hub/subscriptions' | '/admin/schedule' | '/admin/academy-office' | '/admin/matches' | '/admin/staff' | '/admin/users' | '/admin/territories' | '/admin/polls' | '/admin/social';
}
export interface AdminSection {
  id: AdminSectionId; name: string; description: string; modules: AdminModule[];
}
interface Entry extends AdminModule {
  scope: 'any' | 'academy' | 'first-team';
  anyPermission: readonly string[];
}
interface Section {
  id: AdminSectionId; name: string; description: string; modules: readonly Entry[];
}
const catalog: readonly Section[] = [
  { id: 'marketing', name: 'Marketing', description: 'Ιστοσελίδα, δημόσιο περιεχόμενο, χορηγοί, καμπάνιες και αιτήματα ενδιαφέροντος.', modules: [
    { id: 'pages', name: 'Σελίδες · Visual Builder', description: 'Δημιουργία σελίδων, οπτική προεπισκόπηση, διάταξη μενού και δημοσίευση με έγκριση ανά οργανισμό.', status: 'live', href: '/admin/website-pages', scope: 'any', anyPermission: ['news:read'] },
    { id: 'news', name: 'Άρθρα & νέα', description: 'Επεξεργασία δημοσιευμένων άρθρων και ιδιωτικά πρόχειρα ανά οργανισμό. Νέα δημοσίευση και έγκριση εκκρεμούν.', status: 'live', href: '/admin/news', scope: 'any', anyPermission: ['news:read'] },
    { id: 'sponsors', name: 'Χορηγοί & συνεργάτες', description: 'Επαληθευμένες και νέες εγγραφές ανά οργανισμό, με ιδιωτικά πρόχειρα, έγκριση, ιστορικό έκδοσης και ελεγχόμενη δημοσίευση. Συμβάσεις και πληρωμές παραμένουν ανενεργές.', status: 'live', href: '/admin/sponsors', scope: 'any', anyPermission: ['sponsors:read'] },
    { id: 'media', name: 'Βιβλιοθήκη εικόνων', description: 'Πραγματικό αρχείο ήδη δημοσιευμένων εικόνων ανά οργανισμό και ασφαλής επιλογή στον Visual Builder. Μεταφορτώσεις και διαγραφές παραμένουν ανενεργές.', status: 'live', href: '/admin/media', scope: 'any', anyPermission: ['gallery:read'] },
    { id: 'social', name: 'Social Control Centre', description: 'Επίσημοι κοινωνικοί λογαριασμοί.', status: 'planned', scope: 'any', anyPermission: ['social:write'] },
    { id: 'campaigns', name: 'Καμπάνιες · Σχεδιασμός', description: 'Ιδιωτικά σχέδια προώθησης, στόχοι, ημερομηνίες, κανάλια και προϋπολογισμός ανά οργανισμό. Χωρίς αποστολή ή χρέωση.', status: 'live', href: '/admin/campaigns', scope: 'any', anyPermission: ['marketing:read'] },
    { id: 'leads', name: 'Ενδιαφερόμενοι Ακαδημίας', description: 'Ιδιωτικός κατάλογος αιτημάτων και ελεγχόμενη καταχώριση επικοινωνίας (χωρίς αυτόματη εγγραφή ή αποστολή).', status: 'live', href: '/admin/leads', scope: 'academy', anyPermission: ['marketing:read'] },
    { id: 'referrals', name: 'Συστάσεις συνεργατών', description: 'Επαληθευμένη αναφορά συστάσεων Ακαδημίας ανά κατάσταση και συνεργάτη.', status: 'live', href: '/admin/referrals', scope: 'academy', anyPermission: ['marketing:read'] },
    { id: 'website_contact', name: 'Μηνύματα ιστοσελίδας', description: 'Ιδιωτικά αιτήματα από τη δημόσια φόρμα επικοινωνίας, ανά εξουσιοδοτημένο οργανισμό.', status: 'live', href: '/admin/marketing/contact-inbox', scope: 'any', anyPermission: [] }
  ] },
  { id: 'education', name: 'Σχολή Ποδοσφαίρου', description: 'Training Hub: εκπαιδευτικό υλικό, μαθήματα, αξιολόγηση, ρυθμός παράδοσης και συνδρομές σχολής.', modules: [
    { id: 'hub_editorial', name: 'Training Hub', description: 'Μαθήματα, εκπαιδευτικό υλικό, εγκρίσεις και διαχείριση της Σχολής Ποδοσφαίρου σύμφωνα με τον ρόλο.', status: 'live', href: '/admin/hub', scope: 'any', anyPermission: ['news:read','academy:read'] },
    { id: 'hub_subscriptions', name: 'Συνδρομές HUB φιλάθλων', description: 'Μόνο Super Admin: πραγματική συγκεντρωτική εικόνα ενεργών επαληθευμένων συνδρομών και sandbox τιμοκαταλόγου ανά οργανισμό. Χωρίς στοιχεία συνδρομητών, επαναλαμβανόμενες χρεώσεις ή μεταβολές.', status: 'live', href: '/admin/hub/subscriptions', scope: 'any', anyPermission: ['finance:read'] }
  ] },
  { id: 'app', name: 'Εφαρμογή & Επικοινωνία', description: 'Επικοινωνία Ακαδημίας και Πρώτης Ομάδας με γονείς, παίκτες και μέλη: ομάδες, μηνύματα, ανακοινώσεις και ειδοποιήσεις.', modules: [
    { id: 'communications', name: 'Κέντρο επικοινωνίας εφαρμογής', description: 'Ενοποιημένη εικόνα ανακοινώσεων, ιδιωτικών συνομιλιών, ειδοποιήσεων και συνημμένων με πραγματικές καταστάσεις υλοποίησης.', status: 'live', href: '/admin/communications', scope: 'any', anyPermission: ['teams:write','academy:write'] },
    { id: 'footvers', name: 'FootVers', description: 'Λειτουργία κοινότητας, ασφάλεια, επιχειρήσεις, διαφημίσεις και χάρτης.', status: 'live', href: '/admin/footvers', scope: 'first-team', anyPermission: ['footvers:manage'] },
    { id: 'fan_network', name: 'Κερκίδα φιλάθλων', description: 'Έλεγχος προφίλ και επικοινωνίας φιλάθλων.', status: 'live', href: '/admin/social', scope: 'first-team', anyPermission: ['users:read'] },
    { id: 'announcements', name: 'Ανακοινώσεις εφαρμογής', description: 'Πρόχειρα, εικόνες και PDF, δημοσίευση ανά ομάδα, αναγνώστες και απόσυρση από την εφαρμογή.', status: 'live', href: '/admin/announcements', scope: 'any', anyPermission: ['teams:write','academy:write'] },
    { id: 'polls', name: 'Δημοσκοπήσεις', description: 'Ερωτήσεις προς μέλη ανά οργανισμό. Κάθε επαληθευμένος λογαριασμός ψηφίζει μία φορά. Η αποθήκευση επιλογών καθαρίζει τις ψήφους της ερώτησης.', status: 'live', href: '/admin/polls', scope: 'any', anyPermission: ['wall:read'] },
    { id: 'messages', name: 'Μηνύματα εφαρμογής', description: 'Ιδιωτικές συνομιλίες, ομαδικά μηνύματα, αντιδράσεις και επιβεβαιώσεις ανάγνωσης· σε υλοποίηση.', status: 'planned', scope: 'any', anyPermission: ['messages:read'] },
    { id: 'app_notifications', name: 'Ειδοποιήσεις εφαρμογής', description: 'Ειδοποιήσεις προς τρέχοντα και επιτρεπόμενα μέλη, με απόπειρες και επαναλήψεις.', status: 'planned', scope: 'any', anyPermission: ['messages:write'] },
    { id: 'app_media', name: 'Συνημμένα εφαρμογής', description: 'Προστατευμένα αρχεία και banner ανακοινώσεων. Καμία δημόσια ανάρτηση.', status: 'planned', scope: 'any', anyPermission: ['messages:write'] }
  ] },
  { id: 'crm', name: 'Παίκτες & εγγραφές', description: 'Εγγραφές, φάκελοι παικτών, οικογένειες και ένταξη σε ομάδα.', modules: [
    { id: 'registrations', name: 'Εγγραφές Ακαδημίας', description: 'Ενιαία λίστα ηλεκτρονικών και χειροκίνητων αιτήσεων, έλεγχος κηδεμόνων και εσωτερικές παραγγελίες. Η εγκεκριμένη αίτηση δεν προσθέτει ακόμη τον παίκτη στο ρόστερ.', status: 'live', href: '/admin/academy-office', scope: 'academy', anyPermission: ['academy:read', 'academy:read_assigned'] }
  ] },
  { id: 'pos', name: 'POS & κατάστημα', description: 'Σημεία πώλησης, κατάλογος και παραγγελίες.', modules: [
    { id: 'registers', name: 'Ταμεία & σημεία πώλησης', description: 'Υφιστάμενη διαχείριση σημείων πώλησης και εξουσιοδοτημένων βαρδιών στο POS. Η πρόσβαση στις ενέργειες ελέγχεται από το API.', status: 'live', href: '/admin/pos', scope: 'any', anyPermission: ['shop:read'] },
    { id: 'products', name: 'Κατάλογος προϊόντων', description: 'Επαληθευμένος κατάλογος και ελεγχόμενη διαχείριση κατηγοριών · χωρίς πωλήσεις.', status: 'live', href: '/admin/pos', scope: 'any', anyPermission: ['shop:read'] },
    { id: 'orders', name: 'Πωλήσεις & παραγγελίες', description: 'Επαληθευμένο ιστορικό συναλλαγών ανά εξουσιοδοτημένη τοποθεσία· εκκρεμείς παραγγελίες δεν σημαίνουν πληρωμή.', status: 'live', href: '/admin/pos', scope: 'any', anyPermission: ['shop:read'] }
  ] },
  { id: 'finance', name: 'Οικονομικά', description: 'Χρεώσεις, εισπράξεις, έξοδα και αναφορές.', modules: [
    { id: 'payabl', name: 'Ακαδημία · Χρεώσεις, PDF & payabl. (sandbox)', description: 'Έκδοση επιλεγμένου μήνα ανά παιδί, καταχώριση μετρητών, λήψη αυθεντικού PDF και δοκιμαστικοί σύνδεσμοι Payabl με προστατευμένο Twilio SMS. Οι πραγματικές αυτόματες εισπράξεις, η παραγωγική διασύνδεση και οι πληρωμές προσωπικού παραμένουν ανενεργές.', status: 'live', href: '/admin/finance', scope: 'any', anyPermission: ['finance:read'] },
    { id: 'charges', name: 'Χρεώσεις & εισπράξεις', description: 'Οφειλές και πληρωμές.', status: 'planned', scope: 'any', anyPermission: ['finance:read'] },
    { id: 'reports', name: 'Αναφορές & έξοδα', description: 'Οικονομικά ανά οργανισμό.', status: 'planned', scope: 'any', anyPermission: ['finance:read'] }
  ] },
  // Keep private operations in the group workspace. Only the Academy
  // calendar and match-day staff's published fixture list have direct entries.
  { id: 'football', name: 'Αγωνιστικό & Ακαδημία', description: 'Ομάδες, προπονήσεις, αγώνες και δοκιμαστικά.', modules: [
    { id: 'published_fixtures', name: 'Δημοσιευμένοι αγώνες', description: 'Πρόγραμμα και αποτελέσματα πρώτης ομάδας για προβολή.', status: 'live', href: '/admin/matches', scope: 'first-team', anyPermission: ['fixtures:read'] },
    { id: 'trials', name: 'Δοκιμαστικά πρώτης ομάδας', description: 'Επαληθευμένη κατάσταση κλειστών εγγραφών.', status: 'live', href: '/admin/trials', scope: 'first-team', anyPermission: ['settings:read'] },
    { id: 'groups', name: 'Ομάδες & τμήματα', description: 'Πραγματικές ομάδες, μέλη και ελεγχόμενη δημιουργία τμημάτων ανά οργανισμό.', status: 'live', href: '/admin/groups', scope: 'any', anyPermission: ['teams:read', 'academy:read'] },
    { id: 'drills', name: 'Βιβλιοθήκη ασκήσεων', description: 'Κεντρική βιβλιοθήκη της Ακαδημίας για όλες τις πόλεις και τοποθεσίες.', status: 'live', href: '/admin/drills', scope: 'academy', anyPermission: ['training:read','training:read_assigned'] },
    { id: 'assigned_groups', name: 'Τα τμήματά μου', description: 'Ανατεθειμένα τμήματα, σχεδιασμός προπονήσεων, υποβολή για έγκριση και παρουσίες.', status: 'live', href: '/admin/schedule', scope: 'academy', anyPermission: ['training:read_assigned'] },
    { id: 'schedule', name: 'Πρόγραμμα προπονήσεων', description: 'Ημερολόγιο και πλάνα προπόνησης ανά τμήμα.', status: 'live', href: '/admin/schedule', scope: 'academy', anyPermission: ['training:read'] },
    { id: 'territories', name: 'Πόλεις, γήπεδα & αγωνιστικοί κατάλογοι', description: 'Ασφαλείς κατάλογοι Ακαδημίας ανά πόλη/τοποθεσία και ανεξάρτητοι κατάλογοι πρώτης ομάδας, με πρόχειρους αγώνες.', status: 'live', href: '/admin/territories', scope: 'any', anyPermission: ['teams:read','academy:read'] },
  ] },
  { id: 'operations', name: 'Οργάνωση & ρυθμίσεις', description: 'Προσωπικό, υποδομές και ασφαλής πρόσβαση.', modules: [
    { id: 'club', name: 'Ταυτότητα & επικοινωνία συλλόγου', description: 'Ξεχωριστά λογότυπα, email, τηλέφωνα, διευθύνσεις και κοινωνικά δίκτυα Πρώτης Ομάδας και Ακαδημίας, με αποθήκευση ανά οργανισμό.', status: 'live', href: '/admin/club', scope: 'any', anyPermission: ['settings:read'] },
    { id: 'onboarding', name: 'Οδηγός διαχειριστή', description: 'Οδηγίες πρώτης χρήσης για διαχειριστές, προπονητές και προσωπικό, με βήματα ανά δικαίωμα.', status: 'live', href: '/admin/onboarding', scope: 'any', anyPermission: ['settings:read','teams:read','academy:read','staff:read','shop:read','messages:read','news:read'] },
    { id: 'staff', name: 'Προσωπικό & προπονητές', description: 'Επαληθευμένοι προπονητές και προστατευμένες αναθέσεις τμημάτων. Ο Super Admin μπορεί να δημιουργεί κανονική εγγραφή προπονητή σε επαληθευμένη ομάδα/τοποθεσία και προαιρετικά να συνδέει υπάρχον λογαριασμό Coach. Ο λογαριασμός δημιουργείται χωριστά και δεν απονέμονται αυτόματα πρόσθετες άδειες.', status: 'live', href: '/admin/staff', scope: 'any', anyPermission: ['teams:write','academy:write'] },
    { id: 'facilities', name: 'Εγκαταστάσεις', description: 'Πραγματικοί κατάλογοι γηπέδων και βάσεων προπόνησης, μέσα από τη διαχείριση πόλεων και τοποθεσιών. Γήπεδα Ακαδημίας ανά πόλη, βάσεις ανά τοποθεσία· πρώτη ομάδα ανεξάρτητα.', status: 'live', href: '/admin/territories', scope: 'any', anyPermission: ['teams:read','academy:read'] },
    { id: 'users', name: 'Χρήστες & δικαιώματα', description: 'Μόνο Super Admin: δημιουργία λογαριασμού με αρχικό κωδικό, προκαθορισμένο ρόλο και οργανισμούς· επαληθευμένος κατάλογος. Απενεργοποίηση, επανενεργοποίηση και ασφαλής αλλαγή ρόλου με ανάκληση συνεδριών. Απαιτείται πρώτα η κατάργηση υφιστάμενων αναθέσεων πόλης, τοποθεσίας, ομάδας ή προσωπικού και η ανάκληση ενεργών χειριστών POS.', status: 'live', href: '/admin/users', scope: 'any', anyPermission: ['users:read'] },
    { id: 'organization', name: 'Ρυθμίσεις οργανισμών', description: 'Ρυθμίσεις εκτός δημόσιου προφίλ.', status: 'planned', scope: 'any', anyPermission: ['settings:read'] }
  ] }
];
// Navigation is presentation-only. Protected API endpoints MUST independently
// verify fresh session role and organization grants. Planned items never
// receive clickable URLs and never imply live POS, CRM or payment operations.
export function adminSectionsFor(user: AdminUser): AdminSection[] {
  // Role capabilities and real server-issued organization grants determine
  // visible modules. No global context toggle limits the workspace.
  const organizations = user.organizations.map(org => org.id);
  const assigned = organizations.some(id => id === 'lefteria_fc' || id === 'lefteria_fc_academy');
  return catalog.flatMap(section => {
    const modules = section.modules.filter(item => {
      if (!assigned) return false;
      if (item.id === 'footvers') return canOperateFootVers(user);
      if (user.role === 'footvers_manager') return false;
      if (item.scope === 'academy' && !organizations.includes('lefteria_fc_academy')) return false;
      if (item.scope === 'first-team' && !organizations.includes('lefteria_fc')) return false;
      if (item.id === 'published_fixtures') return user.role==='matchday_editor' &&
        hasAdminPermission(user.permissions,'teams:read') && hasAdminPermission(user.permissions,'fixtures:read');
      if (item.id === 'schedule') return ['super_admin','manager'].includes(user.role) && hasAdminPermission(user.permissions,'training:read');
      if (item.id === 'assigned_groups') return user.role==='coach' && hasAdminPermission(user.permissions,'training:read_assigned');
      if (item.id === 'drills') return ['super_admin','manager','coach'].includes(user.role) && item.anyPermission.some(permission=>hasAdminPermission(user.permissions,permission));
      if (item.id === 'club') return canReadClub(user);
      if (item.id === 'trials') return canViewFirstTeamTrials(user);
      if (item.id === 'registrations') return ['manager','super_admin'].includes(user.role) &&
        organizations.includes('lefteria_fc_academy');
      if (item.id === 'registers' && user.role==='cashier') return hasAdminPermission(user.permissions,'shop:operate');
      if (item.id === 'orders') return canReadPosSiteSales(user,'lefteria_fc') ||
        canReadPosSiteSales(user,'lefteria_fc_academy');
      // Legacy organization-wide provider finance is not accessible to managers.
      // Server-side provider/fee operations are independently Super Admin-only.
      if (['payabl','charges','reports'].includes(item.id)) return ['super_admin','accountant'].includes(user.role) &&
        hasAdminPermission(user.permissions,'finance:read');
      if (item.id === 'users' || item.id === 'fan_network') return user.role === 'super_admin' && hasAdminPermission(user.permissions,'users:read');
      if (item.id === 'website_contact') return user.role==='super_admin';
      if (item.id === 'hub_editorial') return trainingHubOrganizations(user).length>0;
      if (item.id === 'hub_subscriptions') return user.role==='super_admin' && hasAdminPermission(user.permissions,'finance:read');
      if (item.id === 'facilities') return ['manager','super_admin'].includes(user.role) && (
        (organizations.includes('lefteria_fc') && hasAdminPermission(user.permissions,'teams:read')) ||
        (organizations.includes('lefteria_fc_academy') && hasAdminPermission(user.permissions,'academy:read')));
      if (item.id === 'staff') return ['manager','super_admin'].includes(user.role) && (
        (organizations.includes('lefteria_fc') && hasAdminPermission(user.permissions,'teams:write')) ||
        (organizations.includes('lefteria_fc_academy') && hasAdminPermission(user.permissions,'academy:write')));
      if (item.id === 'onboarding') return ['manager','super_admin'].includes(user.role);
      if (item.id === 'leads' || item.id === 'referrals') return (['manager','super_admin'].includes(user.role) &&
        organizations.includes('lefteria_fc_academy') &&
        hasAdminPermission(user.permissions,'marketing:read'));
      if (item.id === 'announcements' || item.id === 'communications') return (['manager','super_admin'].includes(user.role) && (
        (organizations.includes('lefteria_fc') && hasAdminPermission(user.permissions,'teams:write')) ||
        (organizations.includes('lefteria_fc_academy') && hasAdminPermission(user.permissions,'academy:write'))));
      if (item.id === 'groups' || item.id === 'fixtures' || item.id === 'territories') return (
        (organizations.includes('lefteria_fc') && hasAdminPermission(user.permissions,'teams:read')) ||
        (organizations.includes('lefteria_fc_academy') && hasAdminPermission(user.permissions,'academy:read'))
      );
      return item.anyPermission.some(permission => hasAdminPermission(user.permissions, permission));
    }).map(({ id, name, description, status, href }): AdminModule =>
      ({ id, name, description, status, ...(href ? { href } : {}) }));
    return modules.length ? [{ id: section.id, name: section.name, description: section.description, modules }] : [];
  });
}
