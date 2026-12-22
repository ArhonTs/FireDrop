package ru.firedrop.app;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.provider.Settings;
import android.view.View;
import android.view.ViewGroup;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;

/** The "About" page: what FireDrop is and where the author can be reached. */
public final class AboutActivity extends Activity {

    private static final String TELEGRAM_URL = "https://t.me/LoioshS";
    private TextView updateButton;
    private TextView updateStatus;
    private ProgressBar updateProgress;
    private GitHubUpdate.Release pendingRelease;
    private File pendingInstall;
    private boolean updateBusy;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        LinearLayout content = Ui.screen(
                this,
                L10n.s("about.title"),
                String.format(L10n.s("about.footer"), App.VERSION),
                L10n.s("about.back")).content;

        content.addView(heroCard());
        content.addView(updateCard());
        content.addView(abilitiesCard());
        content.addView(authorCard());
    }

    private View heroCard() {
        LinearLayout card = Ui.card(this);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        params.bottomMargin = Ui.dp(this, 14);
        card.setLayoutParams(params);

        card.addView(Ui.text(this, L10n.s("about.hero.title"), 18, Ui.TEXT, true));
        TextView body = Ui.text(this,
                L10n.s("about.hero.body"),
                14, Ui.MUTED, false);
        body.setPadding(0, Ui.dp(this, 8), 0, 0);
        card.addView(body);
        return card;
    }

    private View abilitiesCard() {
        LinearLayout card = Ui.card(this);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        params.bottomMargin = Ui.dp(this, 14);
        card.setLayoutParams(params);

        card.addView(Ui.text(this, L10n.s("about.facts.title"), 18, Ui.TEXT, true));

        String[] facts = {
                L10n.s("about.fact1"),
                L10n.s("about.fact2"),
                L10n.s("about.fact3"),
                L10n.s("about.fact4"),
        };
        for (String fact : facts) {
            TextView line = Ui.text(this, fact, 14, Ui.MUTED, false);
            line.setPadding(0, Ui.dp(this, 6), 0, 0);
            card.addView(line);
        }
        return card;
    }

    private View updateCard() {
        LinearLayout card = Ui.card(this);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        params.bottomMargin = Ui.dp(this, 14);
        card.setLayoutParams(params);

        card.addView(Ui.text(this, L10n.s("update.title"), 18, Ui.TEXT, true));
        updateStatus = Ui.text(this, L10n.s("update.default"), 14, Ui.MUTED, false);
        updateStatus.setPadding(0, Ui.dp(this, 8), 0, Ui.dp(this, 14));
        card.addView(updateStatus);

        updateProgress = Ui.progressBar(this, Ui.ACCENT);
        updateProgress.setVisibility(View.GONE);
        card.addView(updateProgress);

        updateButton = Ui.button(this, L10n.s("update.check"), false);
        LinearLayout.LayoutParams buttonParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        buttonParams.topMargin = Ui.dp(this, 10);
        card.addView(updateButton, buttonParams);
        updateButton.setOnClickListener(v -> {
            if (updateBusy) return;
            if (pendingRelease == null) checkForUpdate();
            else downloadUpdate();
        });
        return card;
    }

    private void checkForUpdate() {
        setUpdateBusy(true);
        updateProgress.setVisibility(View.GONE);
        updateStatus.setText(L10n.s("update.checking"));
        new Thread(() -> {
            try {
                GitHubUpdate.Release release = GitHubUpdate.check(App.VERSION);
                runOnUiThread(() -> {
                    if (isFinishing() || isDestroyed()) return;
                    pendingRelease = release;
                    if (release == null) {
                        updateStatus.setText(L10n.s("update.latest"));
                        updateButton.setText(L10n.s("update.check"));
                    } else {
                        updateStatus.setText(String.format(L10n.s("update.available"), release.version));
                        updateButton.setText(String.format(L10n.s("update.download"), release.version));
                    }
                    setUpdateBusy(false);
                });
            } catch (Exception error) {
                runOnUiThread(() -> showCheckError());
            }
        }, "firedrop-update-check").start();
    }

    private void showCheckError() {
        if (isFinishing() || isDestroyed()) return;
        updateStatus.setText(L10n.s("update.error.check"));
        setUpdateBusy(false);
    }

    private void downloadUpdate() {
        GitHubUpdate.Release release = pendingRelease;
        if (release == null) return;
        setUpdateBusy(true);
        updateProgress.setVisibility(View.VISIBLE);
        updateProgress.setProgress(0);
        updateStatus.setText(String.format(L10n.s("update.downloading"), 0));
        new Thread(() -> {
            try {
                File downloaded = GitHubUpdate.download(this, release, (received, total) -> {
                    if (total <= 0) return;
                    int percent = (int) Math.min(100, received * 100 / total);
                    runOnUiThread(() -> {
                        if (isFinishing() || isDestroyed()) return;
                        updateProgress.setProgress(percent * 10);
                        updateStatus.setText(String.format(L10n.s("update.downloading"), percent));
                    });
                });
                runOnUiThread(() -> {
                    if (isFinishing() || isDestroyed()) return;
                    updateStatus.setText(L10n.s("update.installing"));
                    setUpdateBusy(false);
                    pendingInstall = downloaded;
                    installDownloaded();
                });
            } catch (Exception error) {
                runOnUiThread(() -> {
                    if (isFinishing() || isDestroyed()) return;
                    updateProgress.setVisibility(View.GONE);
                    updateStatus.setText(L10n.s("update.error.download"));
                    setUpdateBusy(false);
                });
            }
        }, "firedrop-update-download").start();
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (pendingInstall != null && getPackageManager().canRequestPackageInstalls()) {
            installDownloaded();
        }
    }

    private void installDownloaded() {
        if (pendingInstall == null) return;
        if (!getPackageManager().canRequestPackageInstalls()) {
            updateStatus.setText(L10n.s("update.permission"));
            try {
                Intent permission = new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                        Uri.parse("package:" + getPackageName()));
                startActivity(permission);
            } catch (Exception error) {
                updateStatus.setText(L10n.s("update.error.install"));
            }
            return;
        }

        File file = pendingInstall;
        pendingInstall = null;
        try {
            Intent install = new Intent(Intent.ACTION_VIEW);
            install.setDataAndType(FileProviderLite.uriForUpdate(file),
                    "application/vnd.android.package-archive");
            install.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            startActivity(install);
        } catch (Exception error) {
            updateStatus.setText(L10n.s("update.error.install"));
        }
    }

    private void setUpdateBusy(boolean busy) {
        updateBusy = busy;
        updateButton.setEnabled(!busy);
        updateButton.setAlpha(busy ? 0.6f : 1f);
    }

    private View authorCard() {
        LinearLayout card = Ui.card(this);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        card.setLayoutParams(params);

        card.addView(Ui.text(this, L10n.s("about.author.title"), 18, Ui.TEXT, true));

        TextView body = Ui.text(this,
                L10n.s("about.author.body"),
                14, Ui.MUTED, false);
        body.setPadding(0, Ui.dp(this, 8), 0, Ui.dp(this, 14));
        card.addView(body);

        TextView open = Ui.button(this, L10n.s("about.author.button"), true);
        open.setOnClickListener(v -> openAuthor());
        card.addView(open);
        return card;
    }

    private void openAuthor() {
        try {
            startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(TELEGRAM_URL)));
        } catch (Exception error) {
            Toast.makeText(this,
                    L10n.s("about.author.fail"),
                    Toast.LENGTH_LONG).show();
        }
    }
}
