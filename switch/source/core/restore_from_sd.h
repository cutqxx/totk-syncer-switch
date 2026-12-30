#ifndef TS_RESTORE_FROM_SD_H
#define TS_RESTORE_FROM_SD_H

#include "config.h"
#include "ports.h"
#include "save_apply.h"
#include "sd_backup.h"

typedef enum {
    RESTORE_APPLIED,            /* the write path ran: see applied */
    RESTORE_GAME_RUNNING,       /* before any change */
    RESTORE_GAME_CHECK_FAILED,
    RESTORE_NO_BACKUPS,         /* no backup of ours on the SD */
    RESTORE_CANCELLED,          /* the backup list or the account list was left, or B at the question */
    RESTORE_BAD_BACKUP,         /* the chosen backup cannot be read or breaks a "valid save ZIP" rule */
    RESTORE_NO_SAVE_ON_CONSOLE
} restore_stage_t;

typedef struct {
    restore_stage_t stage;
    apply_kind_t applied;               /* RESTORE_APPLIED: APPLY_OK is a restored backup */
    char message[2 * TS_LINE_SIZE];     /* what the user reads; ASCII */
    char chosen[SD_BACKUP_NAME_SIZE];   /* the backup being restored */
    char safety[SD_BACKUP_NAME_SIZE];   /* the before-restore backup of the save it replaced, once made */
} restore_result_t;

/* "L - Restore SD backup" (slice 3.2). Order: check the game -> list the SD backups (newest first) -> the user picks one
   -> read it and check it like a ZIP from the PC -> pick the account -> ask "Restore ...? A/B" -> the shared safe write
   path (save_apply_zip with a before-restore backup of the current save). Nothing touches the network. */
void restore_from_sd(const sync_env_t *env, const config_t *cfg, restore_result_t *out);

#endif
