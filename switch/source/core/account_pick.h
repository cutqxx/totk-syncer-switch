#ifndef TS_ACCOUNT_PICK_H
#define TS_ACCOUNT_PICK_H

#include "ports.h"

typedef enum {
    PICK_NO_SAVE,   /* no account has a TotK save */
    PICK_LIST_FAILED, /* the saves could not be listed: *error_code says why */
    PICK_CHOSEN,    /* *chosen is set (the only account, or the user's choice) */
    PICK_CANCELLED  /* the user backed out of the list */
} pick_status_t;

/* 0 accounts: PICK_NO_SAVE. 1 account: chosen without asking. Several: ui->choose_account under title.
   error_code (may be NULL) is set for PICK_LIST_FAILED. */
pick_status_t account_pick(const sync_env_t *env, const char *title, account_t *chosen, uint32_t *error_code);

/* Text of the account list screen: title, one line per account (the selected one marked with ">"), button hints. */
void account_menu_render(const char *title, const account_t *list, int count, int selected, char *out, size_t out_size);

#endif
