#ifndef TS_TRANSFER_PROGRESS_H
#define TS_TRANSFER_PROGRESS_H

#include "http.h"
#include "ports.h"

/* Shows "<text> NN%" with ui->show_progress while a request runs, once per whole percent. */
typedef struct {
    const sync_env_t *env;
    const char *format; /* one %d for the percent, for example TXT_PROGRESS_SENDING */
    int shown;          /* the last percent shown; -1 before the first */
} transfer_progress_t;

/* Hooks progress into req. progress must outlive the request. */
void transfer_progress_attach(transfer_progress_t *progress, const sync_env_t *env, const char *format,
                              http_request_t *req);

/* The percent to show for done out of total bytes, 0..100; -1 while the total is not known. */
int transfer_progress_percent(int64_t done, int64_t total);

#endif
