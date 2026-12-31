package cy.lefteria.member;

import android.content.res.ColorStateList;
import android.widget.*;
import java.util.function.IntConsumer;
import static cy.lefteria.member.MemberActivity.*;

final class ClubAwardsUI {
    static void show(MemberActivity ui,ClubAwards page,boolean history,Runnable header,IntConsumer load,Runnable seen) {
        header.run();
        if (page.offset==0) {
            ClubDirectory.tabs(ui,"Συλλογή","Ιστορικό",history,()->{
                if (history) show(ui,page,false,header,load,seen);
            },()->{
                if (!history) show(ui,page,true,header,load,seen);
            });
        }
        if (history) {
            if (page.offset>0) ui.button("Πίσω στη συλλογή",()->load.accept(0));
            if (page.history.isEmpty()) ui.text("Δεν υπάρχουν διακρίσεις για τον παίκτη σε αυτή τη σελίδα.");
            LinearLayout rows=ClubDirectory.column(ui);
            ui.illustration(rows);
            history(ui,page,rows,0);
            if (page.offset>50) ui.button("Νεότεροι αγώνες",()->load.accept(page.offset-50));
            if (page.more && page.offset<100000) ui.button("Παλαιότεροι αγώνες",()->load.accept(page.offset+50));
        } else {
            if (!page.notices.isEmpty()) {
                ui.accent("Νέες διακρίσεις · "+page.notices.size());
                for (var item:page.notices) {
                    ui.label(ClubAwards.label(item.code()),16,PAPER,true);
                    ui.label(item.context(),14,MUTED,false);
                }
                ui.button("Τα είδα",seen);
            }
            if (page.collection.isEmpty()) ui.text("Δεν υπάρχουν ακόμη στοιχεία για τη συλλογή.");
            else {
                long earned=page.collection.stream().filter(ClubAwards.Badge::earned).count();
                ui.accent(earned+" από "+page.collection.size()+" διακρίσεις");
                for (var badge:page.collection) {
                    var card=ClubDirectory.column(ui);
                    int pad=ui.dp(14);
                    card.setPadding(0,pad,0,pad);
                    String label=ClubAwards.label(badge.code());
                    ui.label(card,label,17,PAPER,true);
                    String count=badge.progress()+" / "+badge.target();
                    ui.label(card,badge.earned()?"Κατακτήθηκε · "+count:count,15,badge.earned()?ACCENT:MUTED,false);
                    ProgressBar bar=new ProgressBar(ui,null,android.R.attr.progressBarStyleHorizontal);
                    bar.setMax(badge.target());
                    bar.setProgress(Math.min(badge.progress(),badge.target()));
                    bar.setProgressTintList(ColorStateList.valueOf(ACCENT));
                    bar.setImportantForAccessibility(ProgressBar.IMPORTANT_FOR_ACCESSIBILITY_NO);
                    card.addView(bar,-1,ui.dp(10));
                    if (!badge.detail().isEmpty()) ui.label(card,badge.detail(),14,MUTED,false);
                    ui.illustration(card);
                }
            }
        }
        ui.button("Ανανέωση",()->load.accept(page.offset));
    }

    private static void history(MemberActivity ui,ClubAwards page,LinearLayout rows,int start) {
        int end=Math.min(page.history.size(),start+12);
        for (int i=start;i<end;i++) {
            var item=page.history.get(i);
            ui.label(rows,item.day(),14,ACCENT,true);
            ui.label(rows,item.title(),17,PAPER,true);
            ui.label(rows,item.detail(),15,MUTED,false).setPadding(0,0,0,ui.dp(16));
        }
        if (end<page.history.size()) {
            Button more=ui.action(rows,"Περισσότερες διακρίσεις",()->{},false);
            more.setOnClickListener(v->{ rows.removeView(more);history(ui,page,rows,end); });
        }
    }
}
