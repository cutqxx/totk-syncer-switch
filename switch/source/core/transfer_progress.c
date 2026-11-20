#include "transfer_progress.h"

#include <stdio.h>

#include "ts_limits.h"

int transfer_progress_percent(int64_t done, int64_t total)
{
    if (total <= 0) {
        return -1;
    }
    if (done <= 0) {
        return 0;
    }
    if (done >= total) {
        return 100;
    }
    return (int)(done * 100 / total);
}

static void report(void *ctx, int64_t done, int64_t total)
{
    transfer_progress_t *progress = ctx;
    int percent = transfer_progress_percent(done, total);
    if (percent < 0 || percent == progress->shown) {
        return;
    }
    char line[TS_LINE_SIZE];
    progress->shown = percent;
    snprintf(line, sizeof line, progress->format, percent);
    progress->env->ui->show_progress(progress->env->ui->ctx, line);
}

void transfer_progress_attach(transfer_progress_t *progress, const sync_env_t *env, const char *format,
                              http_request_t *req)
{
    progress->env = env;
    progress->format = format;
    progress->shown = -1;
    req->on_progress = report;
    req->progress_ctx = progress;
}
