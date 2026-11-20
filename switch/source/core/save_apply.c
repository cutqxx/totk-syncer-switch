#include "save_apply.h"

#include <ctype.h>
#include <stdarg.h>
#include <stdio.h>
#include <string.h>

#include "backup_to_sd.h"
#include "env_log.h"
#include "paths.h"
#include "save_steps.h"
#include "save_write.h"
#include "text.h"

typedef struct {
    const sync_env_t *env;
    const config_t *cfg;
    const apply_request_t *request;
    char *backup;
    char *message;
    size_t message_size;
    int64_t journal_bytes;
} apply_t;

static apply_kind_t say(apply_t *a, apply_kind_t kind, const char *format, ...) __attribute__((format(printf, 3, 4)));

static apply_kind_t say(apply_t *a, apply_kind_t kind, const char *format, ...)
{
    va_list args;
    va_start(args, format);
    vsnprintf(a->message, a->message_size, format, args);
    va_end(args);
    return kind;
}

static void log_note(const apply_t *a, const char *format, ...) __attribute__((format(printf, 2, 3)));

static void log_note(const apply_t *a, const char *format, ...)
{
    char note[TS_LINE_SIZE + TS_PATH_SIZE];
    va_list args;
    va_start(args, format);
    vsnprintf(note, sizeof note, format, args);
    va_end(args);
    env_log_note(a->env, note);
}

static long long to_kb(int64_t bytes)
{
    return (long long)((bytes + 1023) / 1024);
}

/* "the PC save" -> "The PC save" at the start of a sentence. */
static void capitalized(const char *what, char *out, size_t out_size)
{
    snprintf(out, out_size, "%s", what);
    out[0] = (char)toupper((unsigned char)out[0]);
}

/* --- before any change ---------------------------------------------------------------------------------------- */

static apply_kind_t check_game(apply_t *a)
{
    switch (save_steps_check_game(a->env, TXT_SWITCH_SAVE_NOT_CHANGED, a->message, a->message_size)) {
    case STEPS_OK: return APPLY_OK;
    case STEPS_GAME_RUNNING: return APPLY_GAME_RUNNING;
    default: return APPLY_GAME_CHECK_FAILED;
    }
}

static apply_kind_t check_fits(apply_t *a)
{
    int64_t data_bytes = 0;
    int64_t total_bytes = a->request->stats->total_bytes;
    const console_port_t *console = a->env->console;
    a->journal_bytes = 0;
    if (!console->read_save_space(console->ctx, a->request->account, &data_bytes, &a->journal_bytes)) {
        log_note(a, "Switch save size unknown: writing without the size check, committing every %lld KB",
                 to_kb(SAVE_WRITE_FALLBACK_BUDGET));
        a->journal_bytes = 0;
        return APPLY_OK;
    }
    log_note(a, "Switch save: %lld B usable, journal %lld B; %s %lld B", (long long)data_bytes,
             (long long)a->journal_bytes, a->request->what, (long long)total_bytes);
    if (total_bytes > data_bytes) {
        char what[64];
        capitalized(a->request->what, what, sizeof what);
        return say(a, APPLY_DOES_NOT_FIT, TXT_MSG_DOES_NOT_FIT, what, to_kb(total_bytes), to_kb(data_bytes));
    }
    return APPLY_OK;
}

static apply_kind_t back_up_current_save(apply_t *a)
{
    backup_kind_t kind = backup_account_before_change(a->env, a->cfg, a->request->account, TS_MAX_SAVE_BYTES,
                                                      a->request->safety_reason, a->backup, a->message, a->message_size);
    if (kind != BACKUP_OK) {
        a->backup[0] = '\0';
        return APPLY_BACKUP_FAILED;
    }
    return APPLY_OK;
}

/* --- writing ---------------------------------------------------------------------------------------------------- */

static bool write_into_save(apply_t *a, zip_reader_t *reader, save_write_result_t *written, uint32_t *mount_error)
{
    const console_port_t *console = a->env->console;
    char root[TS_PATH_SIZE];
    if (!console->mount_save_readwrite(console->ctx, a->request->account, root, sizeof root, mount_error)) {
        memset(written, 0, sizeof *written);
        return false;
    }
    save_write_zip(a->env->files, console, root, reader, a->journal_bytes, written);
    console->unmount_save(console->ctx);
    log_note(a, "Save write: %s, %d commits%s%s", written->is_ok ? "ok" : "FAILED", written->commits,
             written->is_ok ? "" : ": ", written->reason);
    return true;
}

static bool restore_safety_backup(apply_t *a, char *reason, size_t reason_size)
{
    body_t backup = { NULL, 0 };
    save_zip_stats_t stats;
    save_write_result_t written;
    uint32_t mount_error = 0;
    save_steps_show(a->env, TXT_STEP_RESTORING_BACKUP, a->backup);
    if (!sd_backup_read(a->env->sd_root, a->backup, &backup)) {
        snprintf(reason, reason_size, "cannot read the backup from the SD");
        return false;
    }
    zip_reader_t *reader = zip_reader_open(backup.data, (size_t)backup.size);
    bool is_ok = save_validate_zip(reader, &stats, reason, reason_size);
    if (is_ok && !write_into_save(a, reader, &written, &mount_error)) {
        snprintf(reason, reason_size, "cannot open the TotK save for writing (error 0x%x)", (unsigned)mount_error);
        is_ok = false;
    } else if (is_ok && !written.is_ok) {
        snprintf(reason, reason_size, "%s", written.reason);
        is_ok = false;
    }
    zip_reader_close(reader);
    body_free(&backup);
    return is_ok;
}

static apply_kind_t offer_restore(apply_t *a, const char *write_reason)
{
    char prompt[2 * TS_LINE_SIZE];
    char backup_path[TS_PATH_SIZE];
    char rel[TS_PATH_SIZE];
    char reason[TS_LINE_SIZE];
    snprintf(rel, sizeof rel, "%s/%s", TS_REL_BACKUP_DIR, a->backup);
    paths_display(rel, backup_path, sizeof backup_path);
    snprintf(prompt, sizeof prompt, TXT_PROMPT_WRITE_FAILED, write_reason, a->backup);
    if (!a->env->ui->confirm(a->env->ui->ctx, prompt)) {
        return say(a, APPLY_LEFT_INCOMPLETE, TXT_MSG_LEFT_INCOMPLETE, write_reason, backup_path);
    }
    if (restore_safety_backup(a, reason, sizeof reason)) {
        char what[64];
        log_note(a, "Backup %s restored after a failed write", a->backup);
        capitalized(a->request->what, what, sizeof what);
        return say(a, APPLY_RESTORED_BACKUP, TXT_RESULT_BACKUP_RESTORED, a->backup, what);
    }
    log_note(a, "Restore of %s failed: %s", a->backup, reason);
    return say(a, APPLY_RESTORE_FAILED, TXT_MSG_RESTORE_FAILED, reason, backup_path);
}

static apply_kind_t write_with_home_locked(apply_t *a)
{
    const console_port_t *console = a->env->console;
    save_write_result_t written;
    uint32_t mount_error = 0;
    apply_kind_t kind = APPLY_OK;
    save_steps_show(a->env, TXT_STEP_WRITING_SAVE, a->request->what);
    console->set_home_blocked(console->ctx, true);
    console->set_keep_awake(console->ctx, true);
    if (!write_into_save(a, a->request->reader, &written, &mount_error)) {
        kind = say(a, APPLY_MOUNT_FAILED, TXT_MSG_RW_MOUNT_FAILED, (unsigned)mount_error);
    } else if (!written.is_ok && !written.is_changed) {
        kind = say(a, APPLY_WRITE_FAILED, TXT_MSG_WRITE_FAILED_UNCHANGED, written.reason);
    } else if (!written.is_ok) {
        kind = offer_restore(a, written.reason);
    }
    console->set_keep_awake(console->ctx, false);
    console->set_home_blocked(console->ctx, false);
    return kind;
}

apply_kind_t save_apply_zip(const sync_env_t *env, const config_t *cfg, const apply_request_t *request,
                            char backup_out[SD_BACKUP_NAME_SIZE], char *message, size_t message_size)
{
    apply_t a = { env, cfg, request, backup_out, message, message_size, 0 };
    backup_out[0] = '\0';
    message[0] = '\0';
    apply_kind_t kind = check_game(&a);
    if (kind == APPLY_OK) {
        kind = check_fits(&a);
    }
    if (kind == APPLY_OK) {
        kind = back_up_current_save(&a);
    }
    if (kind == APPLY_OK) {
        kind = check_game(&a);
    }
    return kind == APPLY_OK ? write_with_home_locked(&a) : kind;
}
