package cy.lefteria.member;

import java.time.LocalDate;
import java.time.YearMonth;
import java.time.format.DateTimeFormatter;
import java.util.*;

import static cy.lefteria.member.ClubDay.*;

/** The family and fee reads must belong to one parent session. No checkout data is retained. */
final class ClubFinance {
    static final String FAMILY="/api/mobile/family", FEES="/api/mobile/finance/training-fees";
    final Map<String,String> labels;
    final List<Fee> fees=new ArrayList<>();

    static Map<String,String> family(String role,Map<String,Object> page) {
        if (!"parent".equals(role)) throw new SecurityException();
        Map<String,String> names=new LinkedHashMap<>();
        Set<String> seen=new HashSet<>();
        for (Map<String,Object> child:rows(page,"children",100)) {
            String id=text(child.get("id"),128), name=text(child.get("name"),200).trim();
            String owner=text(child.get("organization_id"),32);
            if (!ClubAgenda.known(owner) || !seen.add(id)) throw new SecurityException();
            if (ClubAgenda.ACADEMY.equals(owner)) names.put(id,name);
        }
        Map<String,Integer> orders=new HashMap<>();
        Map<String,String> labels=new LinkedHashMap<>();
        names.forEach((id,name)->labels.put(id,Collections.frequency(names.values(),name)>1 ?
                name+" ("+orders.merge(name,1,Integer::sum)+")" : name));
        return Collections.unmodifiableMap(labels);
    }

    ClubFinance(String role,Map<String,String> family,Map<String,Object> page) {
        if (!"parent".equals(role)) throw new SecurityException();
        labels=family;
        Set<String> ids=new HashSet<>();
        for (Map<String,Object> row:rows(page,"fees",100)) {
            Fee fee=new Fee(row);
            if (!family.containsKey(fee.child) || !ids.add(fee.id)) throw new SecurityException();
            fees.add(fee);
        }
    }

    enum Bucket {
        DUE("Για πληρωμή έως σήμερα"), UPCOMING("Επόμενες χρεώσεις"),
        PENDING("Σε επεξεργασία"), REVIEW("Προς έλεγχο"), PAID("Εξοφλημένες");
        final String label;
        Bucket(String label) { this.label=label; }
    }

    enum Filter {
        ALL("Όλες οι χρεώσεις"), DUE("Έως σήμερα"), UPCOMING("Επόμενες χρεώσεις"),
        PROCESSING("Επεξεργασία και έλεγχος"), RECEIPTS("Αποδείξεις");
        final String label;
        Filter(String label) { this.label=label; }
        boolean includes(Bucket group) {
            return switch (this) {
                case ALL -> true;
                case DUE -> group==Bucket.DUE;
                case UPCOMING -> group==Bucket.UPCOMING;
                case PROCESSING -> group==Bucket.REVIEW || group==Bucket.PENDING;
                case RECEIPTS -> group==Bucket.PAID;
            };
        }
    }
    int countFees(String selected,Filter filter,LocalDate today) {
        if (selected!=null && !labels.containsKey(selected)) throw new SecurityException();
        int count=0;
        for (Fee fee:fees)
            if ((selected==null || selected.equals(fee.child)) && filter.includes(fee.bucket(today))) count++;
        return count;
    }

    static final class Fee {
        final String id,child;
        final YearMonth month;
        final LocalDate due;
        final int cents;
        private final String status,payment;
        Fee(Map<String,Object> raw) {
            id=text(raw.get("id"),36).toLowerCase(Locale.ROOT);
            child=text(raw.get("player_id"),128);
            String billed=text(raw.get("fee_month"),10);
            month=YearMonth.parse(billed.substring(0,7));
            due=LocalDate.parse(text(raw.get("due_date"),10));
            cents=count(raw.get("amount_cents"));
            status=text(raw.get("status"),32);
            payment=text(raw.get("payment_status"),32);
            if (!id.matches("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}") ||
                    !billed.equals(month+"-01") || month.getYear()<2000 || month.getYear()>2099 ||
                    due.getYear()<2000 || due.getYear()>2099 || cents<1 || cents>100000000 ||
                    !"EUR".equals(raw.get("currency")) || !status.matches("issued|paid|review_required") ||
                    !payment.matches("not_created|initiating|ready|awaiting_settlement|paid|failed|review_required"))
                throw new SecurityException();
        }
        Bucket bucket(LocalDate today) {
            if ("paid".equals(status)) return Bucket.PAID;
            if ("review_required".equals(status) || "review_required".equals(payment) || "paid".equals(payment))
                return Bucket.REVIEW;
            if ("awaiting_settlement".equals(payment) || "initiating".equals(payment)) return Bucket.PENDING;
            return due.isAfter(today) ? Bucket.UPCOMING : Bucket.DUE;
        }
        String receipt() {
            if (!"paid".equals(status)) throw new SecurityException();
            return "/api/mobile/finance/invoices/"+id+".pdf";
        }
        String date() { return due.format(DateTimeFormatter.ofPattern("dd/MM/yyyy",Locale.ROOT)); }
    }

    static String money(long cents) {
        return String.format(Locale.ROOT,"%d,%02d €",cents/100,cents%100);
    }
    List<Fee> items(String child,Bucket group,LocalDate day) {
        if (child!=null && !labels.containsKey(child)) throw new SecurityException();
        List<Fee> filtered=new ArrayList<>();
        for (Fee fee:fees) if ((child==null || child.equals(fee.child)) && fee.bucket(day)==group) filtered.add(fee);
        filtered.sort(group==Bucket.PAID ? Comparator.comparing((Fee f)->f.month).reversed() :
                Comparator.comparing(f->f.due));
        return filtered;
    }
    Fee verifiedReceipt(String selected,String child,String id) {
        if (selected!=null && !child.equals(selected)) throw new SecurityException();
        for (Fee fee:fees) if (fee.id.equals(id) && fee.child.equals(child) && "paid".equals(fee.status)) return fee;
        throw new SecurityException();
    }
    static boolean pdf(byte[] data) {
        return data!=null && data.length>=500 && data.length<=2000000 && data[0]=='%' &&
                data[1]=='P' && data[2]=='D' && data[3]=='F' && data[4]=='-';
    }
}
