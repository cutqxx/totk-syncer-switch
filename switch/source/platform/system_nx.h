#ifndef TS_SYSTEM_NX_H
#define TS_SYSTEM_NX_H

#include <stdbool.h>

#include "account.h"
#include "game_guard.h"

/* Opens pmdmnt and account services and remembers the results. A service that failed to open is never called: the
   probe then reports "cannot check" with the error, and accounts are listed without nicknames. */
void system_nx_init(void);
void system_nx_exit(void);

/* console_port_t.find_game_process: pmdmntGetProcessId(TotK) and our own pid (svcGetProcessId). */
void system_nx_find_game_process(void *ctx, game_process_info_t *out);

/* console_port_t.list_accounts_with_save: Account-type TotK saves in the user save space, with ASCII nicknames;
   -1 and the error when the save list cannot be opened. */
int system_nx_list_accounts_with_save(void *ctx, account_t *out, int max, uint32_t *error_code);

/* console_port_t.set_home_blocked: appletBeginBlockingHomeButton / appletEndBlockingHomeButton. */
void system_nx_set_home_blocked(void *ctx, bool is_blocked);

/* console_port_t.set_keep_awake: media playback state on, so the screen does not dim and the console does not sleep. */
void system_nx_set_keep_awake(void *ctx, bool is_awake);

#endif
