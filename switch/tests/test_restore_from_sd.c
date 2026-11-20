#include <dirent.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>

#include "restore_from_sd.h"
#include "save_pack.h"
#include "test.h"
#include "test_fs.h"
#include "test_support.h"
#include "test_zip_read.h"

#define BACKUPS_REL "switch/totk-sync/backups"
#define NEWER "totk-20261105-090000-before-pull.zip"
#define OLDER "totk-20261103-142501-manual.zip"
#define SAFETY "totk-20261107-120000-before-restore.zip"
#define NOT_CHANGED "Switch save not changed"
#define IDENTITY_SIZE 8192

typedef struct {
    fake_world_t world;
    fake_console_t console;
    faulty_files_t files;
    config_t cfg;
    char save[256];
    char sd[256];
    char save_before[IDENTITY_SIZE];
    char newer_tree[IDENTITY_SIZE]; /* the content of NEWER: contracts/save-tree */
    char older_tree[IDENTITY_SIZE]; /* the content of OLDER: a small save of its own */
    restore_result_t result;
} restore_fixture_t;

static void put_backup(restore_fixture_t *f, const char *source_root, int day, int hour, int minute, int second,
                       sd_backup_reason_t reason)
{
    struct tm when;
    memset(&when, 0, sizeof when);
    when.tm_year = 126;
    when.tm_mon = 10;
    when.tm_mday = day;
    when.tm_hour = hour;
    when.tm_min = minute;
    when.tm_sec = second;
    body_t zip = { NULL, 0 };
    pack_stats_t stats;
    sd_backup_result_t written;
    CHECK_INT_EQ(save_pack_dir(source_root, &when, TS_MAX_SAVE_BYTES, &zip, &stats), PACK_OK);
    CHECK(sd_backup_write(file_ops_stdio(), f->sd, &when, reason, &zip, 20, &written));
    body_free(&zip);
}

/* The Switch holds its current save; the SD holds two backups: NEWER (contracts/save-tree) and OLDER (a small save). */
static void fixture_open(restore_fixture_t *f)
{
    memset(f, 0, sizeof *f);
    fake_world_init(&f->world, NULL, 0);
    fake_console_init(&f->console, &f->world);
    faulty_files_init(&f->files);
    test_make_config(&f->cfg);
    CHECK(test_fs_make_root(f->save, sizeof f->save));
    CHECK(test_fs_write_file(f->save, "option.sav", "current option", 14));
    CHECK(test_fs_write_file(f->save, "slot_00/progress.sav", "current progress", 16));
    CHECK(test_fs_write_file(f->save, "slot_02/only-now.sav", "current only", 12));
    CHECK(test_fs_make_root(f->sd, sizeof f->sd));
    snprintf(f->console.mount_root, sizeof f->console.mount_root, "%s", f->save);
    f->console.is_space_known = true;
    f->console.data_bytes = 32LL * 1024 * 1024;
    f->console.journal_bytes = 8LL * 1024 * 1024;
    f->world.env.sd_root = f->sd;
    f->world.env.files = &f->files.ops;
    f->world.confirm_answer = true;
    f->world.choose_item_result = 0;

    char newer[256];
    CHECK(test_fs_make_contract_save(newer, sizeof newer));
    test_tree_identity(newer, f->newer_tree, sizeof f->newer_tree);
    put_backup(f, newer, 5, 9, 0, 0, SD_BACKUP_BEFORE_PULL);
    char older[256];
    CHECK(test_fs_make_root(older, sizeof older));
    CHECK(test_fs_write_file(older, "option.sav", "older option", 12));
    CHECK(test_fs_write_file(older, "slot_01/progress.sav", "older progress", 14));
    test_tree_identity(older, f->older_tree, sizeof f->older_tree);
    put_backup(f, older, 3, 14, 25, 1, SD_BACKUP_MANUAL);

    test_tree_identity(f->save, f->save_before, sizeof f->save_before);
}

static void fixture_close(restore_fixture_t *f)
{
    CHECK(!f->console.is_mounted);
    CHECK(!f->console.is_home_blocked);
    CHECK(!f->world.is_kept_awake);
    CHECK_INT_EQ(f->world.net_calls, 0); /* a restore from the SD never talks to the PC */
    CHECK(test_is_ascii_text(f->result.message));
    fake_world_release(&f->world);
}

static void run_restore(restore_fixture_t *f)
{
    restore_from_sd(&f->world.env, &f->cfg, &f->result);
}

static void save_identity(const restore_fixture_t *f, char *out)
{
    test_tree_identity(f->save, out, IDENTITY_SIZE);
}

static bool sd_has(const restore_fixture_t *f, const char *name)
{
    char path[512];
    struct stat info;
    snprintf(path, sizeof path, "%s/%s/%s", f->sd, BACKUPS_REL, name);
    return stat(path, &info) == 0;
}

static void assert_untouched(restore_fixture_t *f)
{
    char now[IDENTITY_SIZE];
    save_identity(f, now);
    CHECK_STR_EQ(now, f->save_before);
    CHECK_INT_EQ(f->console.rw_mount_calls, 0);
    CHECK_INT_EQ(f->console.commit_calls, 0);
    CHECK(!sd_has(f, SAFETY));
}

/* --- the main path ------------------------------------------------------------------------------------------- */

static void the_list_shows_our_backups_newest_first_with_date_and_reason(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    CHECK(test_fs_write_file(f.sd, BACKUPS_REL "/someone-elses.zip", "x", 1));
    f.world.choose_item_result = -1;

    run_restore(&f);

    CHECK_INT_EQ(f.world.choose_item_calls, 1);
    CHECK_STR_EQ(f.world.choose_item_title, "Choose the SD backup to restore (newest first)");
    CHECK_INT_EQ(f.world.choose_item_offered, 2);
    CHECK_STR_EQ(f.world.choose_items[0], "2026-11-05 09:00  Before Get from PC");
    CHECK_STR_EQ(f.world.choose_items[1], "2026-11-03 14:25  Manual backup");
    fixture_close(&f);
}

static void the_chosen_backup_is_written_exactly_and_the_replaced_save_is_backed_up_first(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    f.world.choose_item_result = 1;

    run_restore(&f);

    CHECK_INT_EQ(f.result.stage, RESTORE_APPLIED);
    CHECK_INT_EQ(f.result.applied, APPLY_OK);
    CHECK_STR_EQ(f.result.message, "RESTORED FROM SD BACKUP " OLDER ". Previous Switch save: " SAFETY);
    char now[IDENTITY_SIZE];
    save_identity(&f, now);
    CHECK_STR_EQ(now, f.older_tree);
    CHECK(sd_has(&f, SAFETY));
    body_t safety = { NULL, 0 };
    CHECK(sd_backup_read(f.sd, SAFETY, &safety));
    test_zip_t listing;
    CHECK(test_zip_open(safety.data, (size_t)safety.size, &listing));
    CHECK(test_zip_find(&listing, "slot_02/only-now.sav") != NULL);
    test_zip_close(&listing);
    body_free(&safety);
    CHECK(sd_has(&f, OLDER));
    CHECK(sd_has(&f, NEWER));
    CHECK(f.console.commit_calls >= 1);
    CHECK_INT_EQ(f.console.home_block_calls, 1);
    CHECK_INT_EQ(f.console.home_unblock_calls, 1);
    CHECK(f.console.was_awake_at_rw_mount);
    fixture_close(&f);
}

static void the_question_names_the_backup_its_size_and_the_account(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    f.world.confirm_answer = false;

    run_restore(&f);

    CHECK_INT_EQ(f.world.confirm_calls, 1);
    CHECK(strncmp(f.world.confirm_prompts[0], "Restore 2026-11-05 09:00  Before Get from PC (", 46) == 0);
    CHECK(strstr(f.world.confirm_prompts[0],
                 " KB) into Player? The current save is backed up first. A - yes, B - no") != NULL);
    fixture_close(&f);
}

/* --- nothing changes ------------------------------------------------------------------------------------------ */

static void b_at_the_question_changes_nothing_and_makes_no_backup(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    f.world.confirm_answer = false;

    run_restore(&f);

    CHECK_INT_EQ(f.result.stage, RESTORE_CANCELLED);
    CHECK_STR_EQ(f.result.message, "Cancelled. " NOT_CHANGED);
    assert_untouched(&f);
    fixture_close(&f);
}

static void leaving_the_backup_list_changes_nothing(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    f.world.choose_item_result = -1;

    run_restore(&f);

    CHECK_INT_EQ(f.result.stage, RESTORE_CANCELLED);
    CHECK_INT_EQ(f.world.confirm_calls, 0);
    CHECK_INT_EQ(f.console.mount_calls, 0);
    assert_untouched(&f);
    fixture_close(&f);
}

static void without_backups_on_the_sd_the_user_is_told_how_to_make_one(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    char empty_sd[256];
    CHECK(test_fs_make_root(empty_sd, sizeof empty_sd));
    f.world.env.sd_root = empty_sd;

    run_restore(&f);

    CHECK_INT_EQ(f.result.stage, RESTORE_NO_BACKUPS);
    CHECK_STR_EQ(f.result.message, "No backups on the SD card yet: Y - Backup to SD makes one. " NOT_CHANGED);
    CHECK_INT_EQ(f.world.choose_item_calls, 0);
    assert_untouched(&f);
    fixture_close(&f);
}

static void a_damaged_backup_is_refused_before_the_question(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    CHECK(test_fs_write_file(f.sd, BACKUPS_REL "/totk-20261106-100000-manual.zip", "not a zip", 9));

    run_restore(&f);

    CHECK_INT_EQ(f.result.stage, RESTORE_BAD_BACKUP);
    CHECK(strncmp(f.result.message, "Backup totk-20261106-100000-manual.zip is invalid: ", 51) == 0);
    CHECK(strstr(f.result.message, ". " NOT_CHANGED) != NULL);
    CHECK_INT_EQ(f.world.confirm_calls, 0);
    assert_untouched(&f);
    fixture_close(&f);
}

static void totk_running_stops_before_the_list(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    f.console.probe.is_found = true;
    f.console.probe.pid = 5;

    run_restore(&f);

    CHECK_INT_EQ(f.result.stage, RESTORE_GAME_RUNNING);
    CHECK_INT_EQ(f.world.choose_item_calls, 0);
    assert_untouched(&f);
    fixture_close(&f);
}

/* --- the shared safe write path ------------------------------------------------------------------------------- */

static void a_write_failing_midway_offers_the_before_restore_backup_and_a_puts_it_back(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    f.files.only_under = f.save;
    f.files.fail_step = FAULT_WRITE;
    f.files.fail_at = 2;

    run_restore(&f);

    CHECK_INT_EQ(f.result.stage, RESTORE_APPLIED);
    CHECK_INT_EQ(f.result.applied, APPLY_RESTORED_BACKUP);
    CHECK_STR_EQ(f.result.message, "Switch save restored from backup " SAFETY ". The backup was not applied");
    CHECK(strstr(f.world.confirm_prompts[1], "A - restore backup " SAFETY ", B - leave as is") != NULL);
    char now[IDENTITY_SIZE];
    save_identity(&f, now);
    CHECK_STR_EQ(now, f.save_before);
    fixture_close(&f);
}

static void a_backup_that_does_not_fit_is_refused_before_the_safety_backup(void)
{
    restore_fixture_t f;
    fixture_open(&f);
    f.console.data_bytes = 10;

    run_restore(&f);

    CHECK_INT_EQ(f.result.applied, APPLY_DOES_NOT_FIT);
    CHECK(strncmp(f.result.message, "The backup does not fit into the Switch save: ", 46) == 0);
    assert_untouched(&f);
    fixture_close(&f);
}

void run_restore_from_sd_tests(void)
{
    RUN_TEST(the_list_shows_our_backups_newest_first_with_date_and_reason);
    RUN_TEST(the_chosen_backup_is_written_exactly_and_the_replaced_save_is_backed_up_first);
    RUN_TEST(the_question_names_the_backup_its_size_and_the_account);
    RUN_TEST(b_at_the_question_changes_nothing_and_makes_no_backup);
    RUN_TEST(leaving_the_backup_list_changes_nothing);
    RUN_TEST(without_backups_on_the_sd_the_user_is_told_how_to_make_one);
    RUN_TEST(a_damaged_backup_is_refused_before_the_question);
    RUN_TEST(totk_running_stops_before_the_list);
    RUN_TEST(a_write_failing_midway_offers_the_before_restore_backup_and_a_puts_it_back);
    RUN_TEST(a_backup_that_does_not_fit_is_refused_before_the_safety_backup);
}
