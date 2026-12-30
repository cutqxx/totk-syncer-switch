#include "get_from_pc.h"

#include <stdarg.h>
#include <stdio.h>
#include <string.h>

#include "api_save.h"
#include "ascii_text.h"
#include "env_log.h"
#include "redact.h"
#include "retry.h"
#include "save_apply.h"
#include "save_fingerprint.h"
#include "save_steps.h"
#include "save_validate.h"
#include "text.h"
#include "transfer_progress.h"
#include "zip_reader.h"

typedef struct {
    const sync_env_t *env;
    const config_t *cfg;
    pull_result_t *out;
    account_t account;
    body_t zip;
    zip_reader_t *reader;
    save_zip_stats_t stats;
    api_get_result_t answer;
} pull_t;

static bool fail(pull_t *p, pull_kind_t kind, const char *format, ...) __attribute__((format(printf, 3, 4)));

static bool fail(pull_t *p, pull_kind_t kind, const char *format, ...)
{
    va_list args;
    va_start(args, format);
    vsnprintf(p->out->message, sizeof p->out->message, format, args);
    va_end(args);
    p->out->kind = kind;
    return false;
}

static void log_note(const pull_t *p, const char *format, ...) __attribute__((format(printf, 2, 3)));

static void log_note(const pull_t *p, const char *format, ...)
{
    char note[TS_LINE_SIZE + TS_PATH_SIZE];
    va_list args;
    va_start(args, format);
    vsnprintf(note, sizeof note, format, args);
    va_end(args);
    env_log_note(p->env, note);
}

static long long to_kb(int64_t bytes)
{
    return (long long)((bytes + 1023) / 1024);
}

static pull_kind_t kind_of(steps_status_t status)
{
    switch (status) {
    case STEPS_GAME_RUNNING: return PULL_GAME_RUNNING;
    case STEPS_GAME_CHECK_FAILED: return PULL_GAME_CHECK_FAILED;
    case STEPS_NO_SAVE_ON_CONSOLE: return PULL_NO_SAVE_ON_CONSOLE;
    case STEPS_CANCELLED: return PULL_CANCELLED;
    default: return PULL_BACKUP_FAILED;
    }
}

static bool step_passed(pull_t *p, steps_status_t status)
{
    if (status != STEPS_OK) {
        p->out->kind = kind_of(status);
    }
    return status == STEPS_OK;
}

static bool game_is_closed(pull_t *p)
{
    return step_passed(p, save_steps_check_game(p->env, TXT_SWITCH_SAVE_NOT_CHANGED, p->out->message,
                                                sizeof p->out->message));
}

/* --- download and check -------------------------------------------------------------------------------------- */

static void describe_download_failure(const pull_t *p, char *out, size_t out_size)
{
    const api_get_result_t *a = &p->answer;
    switch (a->kind) {
    case API_GET_UNREACHABLE: snprintf(out, out_size, "%s", TXT_MSG_NOT_REACHABLE); break;
    case API_GET_NETWORK_ERROR: snprintf(out, out_size, TXT_MSG_NETWORK_OTHER, a->curl_code); break;
    case API_GET_WRONG_TOKEN: snprintf(out, out_size, "%s", TXT_MSG_WRONG_TOKEN); break;
    case API_GET_FORBIDDEN: snprintf(out, out_size, "%s", TXT_MSG_FORBIDDEN); break;
    case API_GET_NOT_LAUNCHER: snprintf(out, out_size, TXT_MSG_NOT_LAUNCHER, p->cfg->pc_host, p->cfg->pc_port); break;
    case API_GET_BAD_RESPONSE: snprintf(out, out_size, "%s", TXT_MSG_BAD_GET_RESPONSE); break;
    case API_GET_GAME_RUNNING: snprintf(out, out_size, "%s", TXT_MSG_PC_GAME_RUNNING); break;
    case API_GET_BUSY: snprintf(out, out_size, "%s", TXT_MSG_PC_BUSY); break;
    default: snprintf(out, out_size, TXT_MSG_HTTP_ERROR, a->http_code); break;
    }
}

static bool download(pull_t *p)
{
    http_request_t request;
    http_response_t response;
    transfer_progress_t progress;
    const console_port_t *console = p->env->console;
    save_steps_show(p->env, "%s", TXT_STEP_DOWNLOADING);
    api_build_get_save_request(p->cfg, &request);
    transfer_progress_attach(&progress, p->env, TXT_PROGRESS_DOWNLOADING, &request);
    console->set_keep_awake(console->ctx, true);
    retry_perform(p->env, &request, &response);
    console->set_keep_awake(console->ctx, false);
    api_interpret_get_save(&response, &p->answer);
    log_note(p, "GET /save: %lld B in %.1f s, HTTP %ld, curl %d", (long long)response.body.size, response.seconds,
             response.http_code, response.curl_code);
    if (p->answer.kind == API_GET_OK) {
        p->zip = response.body;
        response.body = (body_t){ NULL, 0 };
    }
    http_response_free(&response);
    switch (p->answer.kind) {
    case API_GET_OK: return true;
    case API_GET_NO_SAVE: return fail(p, PULL_DOWNLOAD_FAILED, "%s", TXT_MSG_PULL_PC_NO_SAVE);
    case API_GET_READ_FAILED: return fail(p, PULL_DOWNLOAD_FAILED, TXT_MSG_PC_READ_FAILED, p->answer.reason);
    default: {
        char reason[TS_LINE_SIZE];
        describe_download_failure(p, reason, sizeof reason);
        redact_secret_inplace(reason, p->cfg->token);
        return fail(p, PULL_DOWNLOAD_FAILED, TXT_MSG_DOWNLOAD_FAILED, reason);
    }
    }
}

static bool check_zip(pull_t *p)
{
    char reason[SAVE_VALIDATE_REASON_SIZE];
    save_steps_show(p->env, TXT_STEP_CHECKING_ZIP, to_kb(p->zip.size));
    p->reader = zip_reader_open(p->zip.data, (size_t)p->zip.size);
    if (!save_validate_zip(p->reader, &p->stats, reason, sizeof reason)) {
        log_note(p, "PC save rejected: %s", reason);
        return fail(p, PULL_INVALID_ZIP, TXT_MSG_PC_SAVE_INVALID, reason);
    }
    return true;
}

/* --- progress on the Switch that never reached the PC (slice 3.1) ---------------------------------------------- */

/* The Switch save is "sent" when it equals the last sync (either direction) or the PC save itself. */
static unsent_t judge_unsent(const char *switch_fingerprint, const api_get_result_t *answer)
{
    if (switch_fingerprint[0] == '\0') {
        return UNSENT_UNKNOWN;
    }
    if (strcmp(switch_fingerprint, answer->fingerprint) == 0) {
        return UNSENT_NONE;
    }
    switch (answer->last_sync) {
    case API_LAST_SYNC_KNOWN:
        return strcmp(switch_fingerprint, answer->last_sync_fingerprint) == 0 ? UNSENT_NONE : UNSENT_FOUND;
    case API_LAST_SYNC_NONE: return UNSENT_FOUND;
    default: return UNSENT_UNKNOWN;
    }
}

/* Mounts the save read-only just long enough to fingerprint it; out stays empty when that fails. */
static void fingerprint_switch_save(pull_t *p, char out[SAVE_FINGERPRINT_SIZE])
{
    const console_port_t *console = p->env->console;
    char root[TS_PATH_SIZE];
    char problem[TS_PATH_SIZE];
    char shown[TS_PATH_SIZE];
    uint32_t error_code = 0;
    out[0] = '\0';
    save_steps_show(p->env, "%s", TXT_STEP_CHECKING_UNSENT);
    if (!console->mount_save_readonly(console->ctx, &p->account, root, sizeof root, &error_code)) {
        log_note(p, "Switch save fingerprint: mount failed (error 0x%x)", (unsigned)error_code);
        return;
    }
    tree_status_t status = save_fingerprint_dir(root, out, problem, sizeof problem);
    console->unmount_save(console->ctx);
    if (status != TREE_OK) {
        ascii_copy(problem, shown, sizeof shown);
        log_note(p, "Switch save fingerprint failed (%d) at '%s'", (int)status, shown);
    }
}

static void check_unsent_progress(pull_t *p)
{
    static const char *const LAST_SYNC_TEXT[] = { "unknown", "none", "known" };
    char switch_fingerprint[SAVE_FINGERPRINT_SIZE];
    fingerprint_switch_save(p, switch_fingerprint);
    p->out->unsent = judge_unsent(switch_fingerprint, &p->answer);
    log_note(p, "Unsent progress check: Switch %s, last sync %s %s, PC %s -> %s",
             switch_fingerprint[0] != '\0' ? switch_fingerprint : "unknown", LAST_SYNC_TEXT[p->answer.last_sync],
             p->answer.last_sync_fingerprint, p->answer.fingerprint,
             p->out->unsent == UNSENT_FOUND ? "NOT SENT" : p->out->unsent == UNSENT_NONE ? "sent" : "unknown");
}

static const char *unsent_warning(unsent_t unsent)
{
    switch (unsent) {
    case UNSENT_FOUND: return TXT_WARN_UNSENT_PROGRESS "\n";
    case UNSENT_UNKNOWN: return TXT_WARN_UNSENT_UNKNOWN "\n";
    default: return "";
    }
}

static bool user_wants_restore(pull_t *p)
{
    char prompt[TS_LINE_SIZE];
    check_unsent_progress(p);
    snprintf(prompt, sizeof prompt, "%s" TXT_PROMPT_RESTORE, unsent_warning(p->out->unsent), p->answer.modified,
             p->stats.files, to_kb(p->stats.total_bytes));
    if (!p->env->ui->confirm(p->env->ui->ctx, prompt)) {
        return fail(p, PULL_CANCELLED, TXT_MSG_CANCELLED, TXT_SWITCH_SAVE_NOT_CHANGED);
    }
    return true;
}

/* --- after A: the shared safe write path, then the ack ---------------------------------------------------------- */

static pull_kind_t pull_kind_of(apply_kind_t kind)
{
    switch (kind) {
    case APPLY_OK: return PULL_OK;
    case APPLY_GAME_RUNNING: return PULL_GAME_RUNNING;
    case APPLY_GAME_CHECK_FAILED: return PULL_GAME_CHECK_FAILED;
    case APPLY_DOES_NOT_FIT: return PULL_DOES_NOT_FIT;
    case APPLY_BACKUP_FAILED: return PULL_BACKUP_FAILED;
    case APPLY_MOUNT_FAILED: return PULL_MOUNT_FAILED;
    case APPLY_WRITE_FAILED: return PULL_WRITE_FAILED;
    case APPLY_RESTORED_BACKUP: return PULL_RESTORED_BACKUP;
    case APPLY_LEFT_INCOMPLETE: return PULL_LEFT_INCOMPLETE;
    default: return PULL_RESTORE_FAILED;
    }
}

static void confirm_to_pc(pull_t *p)
{
    http_request_t request;
    http_response_t response;
    body_t ack = { NULL, 0 };
    bool is_recorded = false;
    if (api_build_ack_request(p->cfg, p->answer.fingerprint, &ack, &request)) {
        retry_perform(p->env, &request, &response);
        is_recorded = api_interpret_ack(&response);
        http_response_free(&response);
    }
    body_free(&ack);
    p->out->kind = is_recorded ? PULL_OK : PULL_OK_ACK_FAILED;
    snprintf(p->out->message, sizeof p->out->message, TXT_RESULT_RESTORED "%s%s", p->out->backup,
             is_recorded ? "" : "\n", is_recorded ? "" : TXT_WARN_ACK_FAILED);
}

static void apply(pull_t *p)
{
    const apply_request_t request = { &p->account, p->reader, &p->stats, SD_BACKUP_BEFORE_PULL, "the PC save" };
    apply_kind_t kind = save_apply_zip(p->env, p->cfg, &request, p->out->backup, p->out->message,
                                       sizeof p->out->message);
    p->out->kind = pull_kind_of(kind);
    if (kind == APPLY_OK) {
        confirm_to_pc(p);
    }
}

void get_from_pc(const sync_env_t *env, const config_t *cfg, pull_result_t *out)
{
    pull_t p;
    memset(&p, 0, sizeof p);
    memset(out, 0, sizeof *out);
    p.env = env;
    p.cfg = cfg;
    p.out = out;
    bool is_ready = game_is_closed(&p)
                    && step_passed(&p, save_steps_pick_account(env, TXT_ACCOUNT_MENU_PULL_TITLE, TXT_SWITCH_SAVE_NOT_CHANGED,
                                                               &p.account, out->message, sizeof out->message))
                    && download(&p) && check_zip(&p) && user_wants_restore(&p);
    if (is_ready) {
        apply(&p);
    }
    zip_reader_close(p.reader);
    body_free(&p.zip);
}
