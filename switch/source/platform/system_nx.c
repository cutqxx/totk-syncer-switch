#include "system_nx.h"

#include <string.h>
#include <switch.h>

#include "ts_limits.h"

#define PM_MODULE 15
#define PM_PROCESS_NOT_FOUND 1

static bool is_pm_process_not_found(Result result)
{
    return R_MODULE(result) == PM_MODULE && R_DESCRIPTION(result) == PM_PROCESS_NOT_FOUND;
}

static Result pm_init_result = 1;
static Result account_init_result = 1;

void system_nx_init(void)
{
    pm_init_result = pmdmntInitialize();
    account_init_result = accountInitialize(AccountServiceType_Application);
}

void system_nx_exit(void)
{
    if (R_SUCCEEDED(account_init_result)) {
        accountExit();
    }
    if (R_SUCCEEDED(pm_init_result)) {
        pmdmntExit();
    }
}

void system_nx_find_game_process(void *ctx, game_process_info_t *out)
{
    (void)ctx;
    u64 pid = 0;
    svcGetProcessId(&out->self_pid, CUR_PROCESS_HANDLE);
    if (R_FAILED(pm_init_result)) {
        out->is_probe_ok = false; /* "cannot check" with the reason, never "not running" */
        out->error_code = (uint32_t)pm_init_result;
        return;
    }
    Result result = pmdmntGetProcessId(&pid, TS_TOTK_TITLE_ID);
    out->pid = pid;
    out->is_found = R_SUCCEEDED(result);
    out->is_probe_ok = R_SUCCEEDED(result) || is_pm_process_not_found(result);
    out->error_code = out->is_probe_ok ? 0 : (uint32_t)result;
}

static void read_nickname(AccountUid uid, char nickname[0x21])
{
    AccountProfile profile;
    AccountProfileBase base;
    nickname[0] = '\0';
    if (R_FAILED(account_init_result) || R_FAILED(accountGetProfile(&profile, uid))) {
        return;
    }
    if (R_SUCCEEDED(accountProfileGet(&profile, NULL, &base))) {
        memcpy(nickname, base.nickname, sizeof base.nickname);
        nickname[sizeof base.nickname] = '\0';
    }
    accountProfileClose(&profile);
}

static bool is_totk_account_save(const FsSaveDataInfo *info)
{
    return info->save_data_type == FsSaveDataType_Account && info->application_id == TS_TOTK_TITLE_ID;
}

static void append_account(const FsSaveDataInfo *info, account_t *out, int index)
{
    char nickname[0x21];
    uint64_t uid[2] = { info->uid.uid[0], info->uid.uid[1] };
    read_nickname(info->uid, nickname);
    account_make(&out[index], uid, nickname, index + 1);
}

int system_nx_list_accounts_with_save(void *ctx, account_t *out, int max, uint32_t *error_code)
{
    (void)ctx;
    FsSaveDataInfoReader reader;
    FsSaveDataInfo info;
    s64 total = 0;
    int count = 0;
    Result opened = fsOpenSaveDataInfoReader(&reader, FsSaveDataSpaceId_User);
    if (R_FAILED(opened)) {
        *error_code = (uint32_t)opened;
        return -1;
    }
    while (count < max && R_SUCCEEDED(fsSaveDataInfoReaderRead(&reader, &info, 1, &total)) && total > 0) {
        if (is_totk_account_save(&info)) {
            append_account(&info, out, count++);
        }
    }
    fsSaveDataInfoReaderClose(&reader);
    return count;
}

void system_nx_set_home_blocked(void *ctx, bool is_blocked)
{
    (void)ctx;
    if (is_blocked) {
        appletBeginBlockingHomeButton(0);
    } else {
        appletEndBlockingHomeButton();
    }
}

void system_nx_set_keep_awake(void *ctx, bool is_awake)
{
    (void)ctx;
    appletSetMediaPlaybackState(is_awake); /* what video players use: no dimming, no auto-sleep */
}
