package cy.lefteria.member;

import android.animation.ValueAnimator;
import android.app.Activity;
import android.app.Application;
import android.content.Intent;
import android.os.Bundle;

/** Only the first ordinary launcher entry in this PlayerX process can play the intro. */
public final class PlayerXApplication extends Application
        implements Application.ActivityLifecycleCallbacks, MemberActivity.IntroHost, Learning.ReadingHost {
    private Activity candidate;
    private IntroDialog dialog;
    private boolean listening;

    @Override public void practice(MemberActivity ui,MemberNavigation.PracticeTarget target) {
        new Reading(ui).open(target);
    }

    @Override public void display(MemberActivity ui,android.widget.LinearLayout content,MemberNavigation.Route route,String name) {
        new SchoolPanel(ui).display(content,route,name);
    }

    @Override public void journeyIntro(MemberActivity ui,String title,String detail) {
        new SchoolPanel(ui).intro(title,detail);
    }

    @Override public void unit(MemberActivity ui,org.json.JSONObject page,boolean completed,
                               Runnable complete,Runnable test,Runnable advance) {
        new SchoolPanel(ui).unit(page,completed,complete,test,advance);
    }

    @Override public void assessment(MemberActivity ui,org.json.JSONObject grade,
                                     org.json.JSONObject questions,org.json.JSONObject submission) {
        new SchoolPanel(ui).assessment(PlayerProgress.assessment(MemberApi.fields(grade),
                MemberApi.fields(questions),MemberApi.fields(submission)));
    }

    @Override public void completed(MemberActivity ui,String title,String detail,boolean personal) {
        new SchoolPanel(ui).completed(title,detail,personal);
    }

    @Override public void onCreate() {
        super.onCreate();
        listening = true;
        registerActivityLifecycleCallbacks(this);
    }

    @Override public void onActivityCreated(Activity activity, Bundle state) {
        // This runs inside super.onCreate, before MemberActivity consumes its launch intent.
        Intent launch = activity.getIntent();
        if (candidate == null && state == null && activity instanceof MemberActivity
                && launch != null && Intent.ACTION_MAIN.equals(launch.getAction())
                && launch.hasCategory(Intent.CATEGORY_LAUNCHER) && launch.getData() == null
                && (launch.getFlags() & Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY) == 0
                && ValueAnimator.areAnimatorsEnabled()) {
            candidate = activity;
        } else dismissIntro();
    }

    @Override public void onActivityResumed(Activity activity) {
        if (candidate != activity || dialog != null) return;
        try {
            dialog = new IntroDialog(activity, this::dismissIntro);
            dialog.show();
        } catch (RuntimeException unavailable) {
            dismissIntro();
        }
    }

    @Override public void dismissIntro() {
        if (!listening) return;
        listening = false;
        unregisterActivityLifecycleCallbacks(this);
        candidate = null;
        if (dialog != null) dialog.dismiss();
        dialog = null;
    }

    @Override public void onActivityPaused(Activity activity) { dismissIntro(); }
    @Override public void onActivityStopped(Activity activity) { dismissIntro(); }
    @Override public void onActivityDestroyed(Activity activity) { dismissIntro(); }
    @Override public void onActivityStarted(Activity activity) {}
    @Override public void onActivitySaveInstanceState(Activity activity, Bundle state) {}
}
