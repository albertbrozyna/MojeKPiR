import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import {
  mdiPaperclip,
  mdiAccountCircleOutline,
  mdiAccountGroupOutline,
  mdiBankCheck,
  mdiBankOutline,
  mdiBankTransferOut,
  mdiBellOutline,
  mdiBookOpenVariantOutline,
  mdiCalculatorVariantOutline,
  mdiCalendarMonthOutline,
  mdiCalendarStar,
  mdiCalendarSync,
  mdiCarOutline,
  mdiCartOutline,
  mdiCashMultiple,
  mdiCashRegister,
  mdiChartBar,
  mdiCheck,
  mdiChevronDown,
  mdiCircleSmall,
  mdiCloudDownloadOutline,
  mdiCloudOffOutline,
  mdiCloudUploadOutline,
  mdiClipboardCheckOutline,
  mdiCogOutline,
  mdiCompareHorizontal,
  mdiContactsOutline,
  mdiDomain,
  mdiEarth,
  mdiFactory,
  mdiFileDocumentOutline,
  mdiFileUploadOutline,
  mdiFormatListBulleted,
  mdiFormatListNumbered,
  mdiGavel,
  mdiHistory,
  mdiKeyOutline,
  mdiMagnify,
  mdiMenu,
  mdiPackageVariantClosed,
  mdiPaletteOutline,
  mdiPercentOutline,
  mdiPiggyBankOutline,
  mdiPrinterOutline,
  mdiPuzzleOutline,
  mdiReceiptTextOutline,
  mdiRobotOutline,
  mdiShapeOutline,
  mdiShieldAccountOutline,
  mdiShieldPlusOutline,
  mdiSwapHorizontal,
  mdiTableLarge,
  mdiTrendingDown,
  mdiTune,
  mdiWalletOutline,
} from '@mdi/js';

/** Nazwy ikon z metadanych menu (serwer, dodatki) → kształt. Nieznana nazwa daje kropkę, więc nowy moduł działa bez zmian w SPA. */
const IKONY: Record<string, string> = {
  attachment: mdiPaperclip,
  event_repeat: mdiCalendarSync,
  account_balance: mdiBankOutline,
  account_balance_wallet: mdiWalletOutline,
  join_inner: mdiBankCheck,
  'bar-chart': mdiChartBar,
  bell: mdiBellOutline,
  book: mdiBookOpenVariantOutline,
  business: mdiDomain,
  calculate: mdiCalculatorVariantOutline,
  calendar: mdiCalendarMonthOutline,
  car: mdiCarOutline,
  category: mdiShapeOutline,
  check: mdiCheck,
  cloud_download: mdiCloudDownloadOutline,
  cloud_off: mdiCloudOffOutline,
  cloud_upload: mdiCloudUploadOutline,
  compare_arrows: mdiCompareHorizontal,
  contacts: mdiContactsOutline,
  description: mdiFileDocumentOutline,
  directions_car: mdiCarOutline,
  event: mdiCalendarStar,
  extension: mdiPuzzleOutline,
  fact_check: mdiClipboardCheckOutline,
  format_list_numbered: mdiFormatListNumbered,
  gavel: mdiGavel,
  health_and_safety: mdiShieldPlusOutline,
  history: mdiHistory,
  inventory: mdiPackageVariantClosed,
  key: mdiKeyOutline,
  konto: mdiAccountCircleOutline,
  list: mdiFormatListBulleted,
  menu: mdiMenu,
  paleta: mdiPaletteOutline,
  percent: mdiPercentOutline,
  payments: mdiCashMultiple,
  point_of_sale: mdiCashRegister,
  precision_manufacturing: mdiFactory,
  print: mdiPrinterOutline,
  public: mdiEarth,
  receipt_long: mdiReceiptTextOutline,
  robot: mdiRobotOutline,
  savings: mdiPiggyBankOutline,
  send_money: mdiBankTransferOut,
  settings: mdiCogOutline,
  shield: mdiShieldAccountOutline,
  shopping_cart: mdiCartOutline,
  smart_toy: mdiRobotOutline,
  strzalka: mdiChevronDown,
  swap_horiz: mdiSwapHorizontal,
  szukaj: mdiMagnify,
  table_rows: mdiTableLarge,
  trending_down: mdiTrendingDown,
  tune: mdiTune,
  upload_file: mdiFileUploadOutline,
  users: mdiAccountGroupOutline,
};

/** Ikona ozdobna (ukryta przed czytnikiem) — nazwę zawsze niesie tekst obok albo `aria-label` przycisku. */
@Component({
  selector: 'mkp-ikona',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<svg viewBox="0 0 24 24" aria-hidden="true" focusable="false">
    <path fill="currentColor" [attr.d]="ksztalt()" />
  </svg>`,
  styles: `
    :host {
      display: inline-flex;
      width: 20px;
      height: 20px;
      flex: none;
    }
    svg {
      width: 100%;
      height: 100%;
    }
  `,
})
export class Ikona {
  readonly nazwa = input.required<string | null>();
  protected readonly ksztalt = computed(() => IKONY[this.nazwa() ?? ''] ?? mdiCircleSmall);
}
