#include "restore_from_sd.h"

#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "env_log.h"
#include "save_steps.h"
#include "save_validate.h"
#include "text.h"
#include "zip_reader.h"

typedef struct {
    const sync_env_t *env;
    const config_t *cfg;
    restore_result_t *out;
    sd_backup_entry_t *backups;
    int backup_count;
    int chosen;
    account_t account;
    body_t zip;
    zip_reader_t *reader;
    save_zip_stats_t stats;
} restore_t;

static bool stop(restore_t *r, restore_stage_t stage, const char *format, ...) __attribute__((format(printf, 3, 4)));

static bool stop(restore_t *r, restore_stage_t stage, const char *format, ...)
{
    va_list args;
    va_start(args, format);
    vsnprintf(r->out->message, sizeof r->out->message, format, args);
    va_end(args);
    r->out->stage = stage;
    return false;
}

static long long to_kb(int64_t bytes)
{
    return (long long)((bytes + 1023) / 1024);
}

static bool game_is_closed(restore_t *r)
{
    switch (save_steps_check_game(r->env, TXT_SWITCH_SAVE_NOT_CHANGED, r->out->message, sizeof r->out->message)) {
    case STEPS_OK: return true;
    case STEPS_GAME_RUNNING: r->out->stage = RESTORE_GAME_RUNNING; return false;
    default: r->out->stage = RESTORE_GAME_CHECK_FAILED; return false;
    }
}

static bool choose_backup(restore_t *r)
{
    r->backups = calloc(SD_BACKUP_MAX_LISTED, sizeof r->backups[0]);
    if (r->backups == NULL) {
        return stop(r, RESTORE_NO_BACKUPS, "%s", TXT_MSG_NO_SD_BACKUPS);
    }
    r->backup_count = sd_backup_list(r->env->sd_root, r->backups, SD_BACKUP_MAX_LISTED);
    if (r->backup_count == 0) {
        return stop(r, RESTORE_NO_BACKUPS, "%s", TXT_MSG_NO_SD_BACKUPS);
    }
    const char *labels[SD_BACKUP_MAX_LISTED];
    for (int i = 0; i < r->backup_count; i++) {
        labels[i] = r->backups[i].label;
    }
    r->chosen = r->env->ui->choose_item(r->env->ui->ctx, TXT_RESTORE_MENU_TITLE, labels, r->backup_count);
    if (r->chosen < 0 || r->chosen >= r->backup_count) {
        return stop(r, RESTORE_CANCELLED, TXT_MSG_CANCELLED, TXT_SWITCH_SAVE_NOT_CHANGED);
    }
    snprintf(r->out->chosen, sizeof r->out->chosen, "%s", r->backups[r->chosen].name);
    return true;
}

static bool backup_is_valid(restore_t *r)
{
    char reason[SAVE_VALIDATE_REASON_SIZE];
    char note[TS_LINE_SIZE];
    save_steps_show(r->env, TXT_STEP_CHECKING_BACKUP, r->out->chosen);
    if (!sd_backup_read(r->env->sd_root, r->out->chosen, &r->zip)) {
        return stop(r, RESTORE_BAD_BACKUP, TXT_MSG_SD_BACKUP_UNREADABLE, r->out->chosen);
    }
    r->reader = zip_reader_open(r->zip.data, (size_t)r->zip.size);
    if (!save_validate_zip(r->reader, &r->stats, reason, sizeof reason)) {
        snprintf(note, sizeof note, "SD backup %s rejected: %s", r->out->chosen, reason);
        env_log_note(r->env, note);
        return stop(r, RESTORE_BAD_BACKUP, TXT_MSG_SD_BACKUP_INVALID, r->out->chosen, reason);
    }
    return true;
}

static bool account_is_chosen(restore_t *r)
{
    switch (save_steps_pick_account(r->env, TXT_ACCOUNT_MENU_RESTORE_TITLE, TXT_SWITCH_SAVE_NOT_CHANGED, &r->account,
                                    r->out->message, sizeof r->out->message)) {
    case STEPS_OK: return true;
    case STEPS_NO_SAVE_ON_CONSOLE: r->out->stage = RESTORE_NO_SAVE_ON_CONSOLE; return false;
    default: r->out->stage = RESTORE_CANCELLED; return false;
    }
}

static bool user_wants_restore(restore_t *r)
{
    char prompt[2 * TS_LINE_SIZE];
    snprintf(prompt, sizeof prompt, TXT_PROMPT_RESTORE_SD, r->backups[r->chosen].label, r->stats.files,
             to_kb(r->stats.total_bytes), r->account.name);
    if (!r->env->ui->confirm(r->env->ui->ctx, prompt)) {
        return stop(r, RESTORE_CANCELLED, TXT_MSG_CANCELLED, TXT_SWITCH_SAVE_NOT_CHANGED);
    }
    return true;
}

static void apply(restore_t *r)
{
    char note[TS_LINE_SIZE];
    const apply_request_t request = { &r->account, r->reader, &r->stats, SD_BACKUP_BEFORE_RESTORE, "the backup" };
    r->out->stage = RESTORE_APPLIED;
    r->out->applied = save_apply_zip(r->env, r->cfg, &request, r->out->safety, r->out->message, sizeof r->out->message);
    if (r->out->applied == APPLY_OK) {
        snprintf(r->out->message, sizeof r->out->message, TXT_RESULT_SD_RESTORED, r->out->chosen, r->out->safety);
        snprintf(note, sizeof note, "SD backup %s restored; the replaced save is %s", r->out->chosen, r->out->safety);
        env_log_note(r->env, note);
    }
}

void restore_from_sd(const sync_env_t *env, const config_t *cfg, restore_result_t *out)
{
    restore_t r;
    memset(&r, 0, sizeof r);
    memset(out, 0, sizeof *out);
    r.env = env;
    r.cfg = cfg;
    r.out = out;
    if (game_is_closed(&r) && choose_backup(&r) && backup_is_valid(&r) && account_is_chosen(&r) && user_wants_restore(&r)) {
        apply(&r);
    }
    zip_reader_close(r.reader);
    body_free(&r.zip);
    free(r.backups);
}
