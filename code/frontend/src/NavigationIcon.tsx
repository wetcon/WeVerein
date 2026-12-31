type NavigationIconProps = {
  name: 'dashboard' | 'home' | 'wallet' | 'menu' | 'profile' | 'asc' | 'desc' | 'filter' | 'columns' | 'members' | 'exits' | 'import' | 'install' | 'administration' | 'organization' | 'administrators' | 'roles' | 'groups' | 'customFields' | 'audit' | 'login' | 'notifications' | 'recycle' | 'quality' | 'contacts' | 'contributions' | 'finance' | 'email' | 'calendar' | 'meetings' | 'tasks' | 'chat' | 'files' | 'integrations' | 'courses'
    | 'forum' | 'poll' | 'add' | 'back' | 'send' | 'flag' | 'lock' | 'unlock' | 'close' | 'refresh' | 'search' | 'save' | 'check'
    | 'file' | 'image' | 'link' | 'more' | 'upload' | 'associations' | 'statistics' | 'share' | 'help' | 'honors'
    | 'card' | 'week' | 'year'
}

/** Zeigt das zur Navigation gehörende Symbol. */
function NavigationIcon({ name }: NavigationIconProps) {
  return (
    <svg className="dt-nav__icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      {name === 'dashboard' && <path d="M3 3h7v9H3zM14 3h7v5h-7zM3 16h7v5H3zM14 12h7v9h-7z"/>}
      {name === 'home' && <path d="m3 11 9-8 9 8M5 10v11h5v-6h4v6h5V10" />}
      {name === 'wallet' && <path d="M3 7V6l14-3v4M3 7h17v4m0 5v5H3V7m18 4h-6a2.5 2.5 0 0 0 0 5h6z" />}
      {name === 'menu' && <path d="M3 5h18M3 12h18M3 19h18"/>}
      {name === 'profile' && <path d="m9 5 7 7-7 7"/>}
      {name === 'asc' && <path d="M12 20V4m-6 6 6-6 6 6"/>}
      {name === 'desc' && <path d="M12 4v16m-6-6 6 6 6-6"/>}
      {name === 'filter' && <path d="M3 4h18l-7 8v7l-4 2v-9z"/>}
      {name === 'columns' && <path d="M3 4h18v16H3zM9 4v16m6-16v16"/>}
      {(name === 'members' || name === 'groups') && <><circle cx="9" cy="8" r="3" /><path d="M3 20v-1a6 6 0 0 1 12 0v1M16 5a3 3 0 0 1 0 6M18 14a5 5 0 0 1 3 5v1" /></>}
      {name === 'exits' && <><path d="M10 4H5v16h5M14 8l4 4-4 4M8 12h10" /></>}
      {name === 'import' && <><path d="M12 3v12M8 11l4 4 4-4M4 17v4h16v-4" /></>}
      {name === 'install' && <><rect x="6" y="2" width="12" height="20" rx="2" /><path d="M12 6v9m-3-3 3 3 3-3M11 19h2" /></>}
      {name === 'administration' && <><path d="M3 10h18M5 10v9M9 10v9M15 10v9M19 10v9M3 20h18M12 3 3 7v3h18V7L12 3Z" /></>}
      {name === 'organization' && <><path d="M4 21V5l8-3 8 3v16M3 21h18M9 21v-5h6v5M8 8h1M15 8h1M8 12h1M15 12h1" /></>}
      {name === 'administrators' && <><circle cx="12" cy="8" r="3" /><path d="M5 21v-1a7 7 0 0 1 14 0v1H5Z" /></>}
      {name === 'roles' && <><circle cx="8" cy="10" r="4" /><path d="m11 13 8 8M16 18l2-2M18 20l2-2" /></>}
      {name === 'customFields' && <><path d="M4 5h2M10 5h10M4 12h10M18 12h2M4 19h3M11 19h9" /><circle cx="8" cy="5" r="2" /><circle cx="16" cy="12" r="2" /><circle cx="9" cy="19" r="2" /></>}
      {name === 'audit' && <><path d="M6 3h12v18H6zM9 8h6M9 12h6M9 16h6" /></>}
      {name === 'login' && <><path d="M13 4h6v16h-6M3 12h12M11 8l4 4-4 4" /></>}
      {name === 'notifications' && <><path d="M5 17h14l-2-3V9a5 5 0 0 0-10 0v5l-2 3ZM10 20h4" /></>}
      {name === 'recycle' && <><path d="M4 6h16M9 6V3h6v3M6 6l1 14h10l1-14M10 10v6M14 10v6" /></>}
      {name === 'quality' && <><circle cx="10" cy="10" r="6" /><path d="m14 14 6 6M7 10l2 2 4-4" /></>}
      {name === 'contacts' && <><path d="M5 3h14v18H5zM3 7h4M3 12h4M3 17h4" /><circle cx="12" cy="9" r="2" /><path d="M9 17a3 3 0 0 1 6 0" /></>}
      {name === 'contributions' && <><circle cx="12" cy="12" r="9" /><path d="M15 8a4 4 0 0 0-5 0 5 5 0 0 0 0 8 4 4 0 0 0 5 0M7 10h7M7 14h7" /></>}
      {name === 'finance' && <><rect x="3" y="6" width="18" height="12" rx="1" /><circle cx="12" cy="12" r="2.5" /><path d="M6 9v6M18 9v6" /></>}
      {name === 'email' && <><rect x="3" y="5" width="18" height="14" rx="1" /><path d="m3 7 9 6 9-6" /></>}
      {name === 'calendar' && <><rect x="3" y="5" width="18" height="16" rx="1" /><path d="M3 10h18M8 3v4M16 3v4" /></>}
      {name === 'meetings' && <><path d="M5 4h14v16H5zM8 8h8M8 12h8M8 16h5" /></>}
      {name === 'tasks' && <><rect x="4" y="4" width="16" height="16" rx="2" /><path d="m8 12 2.5 2.5L16 9" /></>}
      {name === 'chat' && <><path d="M4 5h16v11H9l-5 4z" /><path d="M8 9h8M8 12h5" /></>}
      {name === 'forum' && <path d="M3 4h15v10H8l-5 4V4m7 13h6l5 4V8" />}
      {name === 'poll' && <path d="M4 4v16h16M8 16v-4m5 4V7m5 9v-6" />}
      {name === 'add' && <path d="M12 5v14M5 12h14" />}
      {name === 'back' && <path d="m14 6-6 6 6 6" />}
      {name === 'send' && <path d="m3 3 18 9-18 9 4-9-4-9Zm4 9h14" />}
      {name === 'flag' && <path d="M5 21V4m0 1h14l-3 4 3 4H5" />}
      {(name === 'lock' || name === 'unlock') && <><rect x="5" y="10" width="14" height="11" rx="2" /><path d={name === 'lock' ? 'M8 10V7a4 4 0 0 1 8 0v3' : 'M8 10V7a4 4 0 0 1 8 0'} /></>}
      {name === 'close' && <path d="m6 6 12 12M18 6 6 18" />}
      {name === 'refresh' && <path d="M20 10a8 8 0 1 0-1 7m1-12v5h-5" />}
      {name === 'search' && <><circle cx="10" cy="10" r="6" /><path d="m15 15 5 5" /></>}
      {name === 'save' && <path d="M4 3h13l3 3v15H4zM8 3v6h8V3M8 21v-7h8v7" />}
      {name === 'file' && <path d="M6 3h8l4 4v14H6zM14 3v4h4" />}
      {name === 'image' && <><rect x="3" y="4" width="18" height="16" rx="1" /><circle cx="9" cy="10" r="2" /><path d="m5 18 5-4 3 2 4-4 4 4" /></>}
      {name === 'link' && <path d="M9 7H7a5 5 0 0 0 0 10h2m6-10h2a5 5 0 0 1 0 10h-2M8 12h8" />}
      {name === 'more' && <path d="M12 5v.01M12 12v.01M12 19v.01" strokeWidth="4" strokeLinecap="round" />}
      {name === 'upload' && <path d="M12 15V3M8 7l4-4 4 4M4 17v4h16v-4" />}
      {name === 'check' && <path d="m5 12 4 4L19 6" />}
      {name === 'files' && <><path d="M3 6h7l2 2h9v11H3z" /><path d="M3 9h18" /></>}
      {name === 'courses' && <><path d="M12 6c-2-1.5-5-2-8-2v14c3 0 6 .5 8 2 2-1.5 5-2 8-2V4c-3 0-6 .5-8 2Z" /><path d="M12 6v14" /></>}
      {name === 'integrations' && <><path d="M10 13a5 5 0 0 0 7 0l2-2a5 5 0 0 0-7-7l-1 1" /><path d="M14 11a5 5 0 0 0-7 0l-2 2a5 5 0 0 0 7 7l1-1" /></>}
      {name === 'associations' && <><path d="M3 21h18M5 21V8l7-5 7 5v13M9 21v-5h6v5M9 11h6" /></>}
      {name === 'statistics' && <><path d="M4 20V4M4 20h16M8 17v-6M12 17V7M16 17v-9M20 17v-4" /></>}
      {name === 'share' && <><circle cx="18" cy="5" r="3" /><circle cx="6" cy="12" r="3" /><circle cx="18" cy="19" r="3" /><path d="m8.6 13.5 6.8 4M15.4 6.5l-6.8 4" /></>}
      {name === 'help' && <><circle cx="12" cy="12" r="9" /><path d="M9.5 9a2.5 2.5 0 1 1 4 2c-1 .75-1.5 1.25-1.5 2.25M12 17v.01" /></>}
      {name === 'honors' && <><circle cx="12" cy="9" r="5" /><path d="m8 13.5-1.5 8L12 18l5.5 3.5L16 13.5" /></>}
      {name === 'card' && <><rect x="3" y="6" width="18" height="12" rx="1" /><path d="M7 10h4M7 14h7" /></>}
      {name === 'week' && <><rect x="3" y="5" width="18" height="16" rx="1" /><path d="M3 10h18M8 3v4M16 3v4M7 13v8M12 13v8M17 13v8" /></>}
      {name === 'year' && <><rect x="3" y="3" width="18" height="18" rx="1" /><path d="M3 9h18M3 15h18M9 3v18M15 3v18" /></>}
    </svg>
  )
}

export default NavigationIcon
