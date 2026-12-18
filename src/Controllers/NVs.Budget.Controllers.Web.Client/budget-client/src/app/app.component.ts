import { TuiRoot, TuiButton, TuiIcon } from "@taiga-ui/core";
import { TuiBlockStatus, TuiNavigation } from "@taiga-ui/layout"
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthComponent } from './auth/auth/auth.component';
import { UserService } from "./auth/user.service";
import { toSignal } from '@angular/core/rxjs-interop';
import { filter } from "rxjs";
import { BudgetSelectorComponent } from "./budget/budget-selector/budget-selector.component";
import { ThemeService } from "./theme.service";
import { AppVersionService } from "./app-version.service";
import { I18nService } from "./i18n/i18n.service";
import { TranslationKey } from "./i18n/dictionaries/en";
import { TranslatePipe } from "./i18n/translate.pipe";
import { LanguageSelectorComponent } from "./i18n/language-selector/language-selector.component";

/** Stable navigation link identifiers; also used in data-testid and the nav.* dictionary keys. */
export type NavLinkKey =
    | 'logbook'
    | 'forecast'
    | 'operations'
    | 'details'
    | 'taggingCriteria'
    | 'transferCriteria'
    | 'logbookCriteria'
    | 'readingSettings'
    | 'retag'
    | 'bulkChanges'
    | 'import'
    | 'manualImport'
    | 'delete'
    | 'transfers';

interface NavLink {
    key: NavLinkKey;
    label: string;
    commands: string[];
}

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, AuthComponent, TuiRoot, TuiNavigation, TuiBlockStatus, RouterLink, RouterLinkActive, BudgetSelectorComponent, LanguageSelectorComponent, TuiButton, TuiIcon, TranslatePipe],
  templateUrl: './app.component.html',
  styleUrl: './app.component.less',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AppComponent {
  title = 'budget-client';
  private readonly newBudgetRoutePattern = new RegExp("^/budget/new(?:/|$)");
  private readonly budgetIdPattern = new RegExp("^/budget/([^/]+)");
  private readonly operationsContextPattern = new RegExp("^/budget/[^/]+/(operations|transfers)(?:/|$)");
  private readonly detailsContextPattern = new RegExp("^/budget/[^/]+/details(?:/|$)");
  private readonly readingSettingsContextPattern = new RegExp("^/budget/[^/]+/reading-settings(?:/|$)");

  private readonly user = inject(UserService);
  private readonly theme = inject(ThemeService);
  private readonly versionService = inject(AppVersionService);
  private readonly router = inject(Router);
  private readonly i18n = inject(I18nService);

  readonly appVersion = toSignal(this.versionService.getVersion(), { initialValue: null as string | null });
  readonly currentUser = this.user.currentUser;
  readonly isAuthenticated = computed(() => this.currentUser().isAuthenticated);
  readonly ownerName = computed(() => this.currentUser().ownerInfo?.name);
  readonly isDarkTheme = this.theme.isDark;

  private readonly navigationEnd = toSignal<NavigationEnd | null>(
    this.router.events.pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd)),
    { initialValue: null },
  );

  readonly currentUrl = computed(() => {
    this.navigationEnd();
    return this.router.url;
  });

  readonly selectedBudgetId = computed(() =>
    this.budgetIdPattern.exec(this.currentUrl())?.[1] ?? null
  );

  readonly navLinks = computed<NavLink[]>(() => {
    const url = this.currentUrl();
    const budgetId = this.selectedBudgetId();

    if (this.newBudgetRoutePattern.test(url)) {
      return [];
    }

    if (!budgetId) {
      return [];
    }

    const isDetailsSelected = this.detailsContextPattern.test(url);
    const isReadingSettingsSelected = this.readingSettingsContextPattern.test(url);
    const baseLinks: { key: NavLinkKey; commands: string[] }[] = [
      { key: 'logbook', commands: ['/budget', budgetId, 'operations', 'logbook'] },
      { key: 'operations', commands: ['/budget', budgetId, 'operations'] },
      { key: 'details', commands: ['/budget', budgetId, 'details'] }
    ];

    if (isDetailsSelected || isReadingSettingsSelected) {
      baseLinks.push(
        { key: 'taggingCriteria', commands: ['/budget', budgetId, 'details', 'tagging'] },
        { key: 'transferCriteria', commands: ['/budget', budgetId, 'details', 'transfers'] },
        { key: 'logbookCriteria', commands: ['/budget', budgetId, 'details', 'logbook'] },
        { key: 'readingSettings', commands: ['/budget', budgetId, 'reading-settings'] },
      );
    }

    const links: { key: NavLinkKey; commands: string[] }[] = this.operationsContextPattern.test(url)
      ? [
          { key: 'logbook', commands: ['/budget', budgetId, 'operations', 'logbook'] },
          { key: 'forecast', commands: ['/budget', budgetId, 'operations', 'forecast'] },
          { key: 'operations', commands: ['/budget', budgetId, 'operations'] },
          { key: 'retag', commands: ['/budget', budgetId, 'operations', 'retag'] },
          { key: 'bulkChanges', commands: ['/budget', budgetId, 'operations', 'bulk-changes'] },
          { key: 'import', commands: ['/budget', budgetId, 'operations', 'import'] },
          { key: 'manualImport', commands: ['/budget', budgetId, 'operations', 'manual-import'] },
          { key: 'delete', commands: ['/budget', budgetId, 'operations', 'delete'] },
          { key: 'transfers', commands: ['/budget', budgetId, 'transfers'] },
          { key: 'details', commands: ['/budget', budgetId, 'details'] }
        ]
      : baseLinks;

    return links.map(link => ({
      ...link,
      label: this.i18n.translate(`nav.${link.key}` as TranslationKey)
    }));
  });

  toggleTheme(): void {
    this.theme.toggleTheme();
  }
}
