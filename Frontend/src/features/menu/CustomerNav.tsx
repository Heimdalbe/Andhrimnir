import { NavLink } from 'react-router'
import menuIcon from '../../assets/icons/utensils.svg'
import walletIcon from '../../assets/icons/wallet.svg'
import accountIcon from '../../assets/icons/account.svg'

export default function CustomerNav() {
  const links = [
    { href: '/menu', name: 'Menu', icon: menuIcon },
    { href: '/tegoed', name: 'Tegoed', icon: walletIcon },
    { href: '/account', name: 'Account', icon: accountIcon },
  ]
  return (
    <nav aria-label="Klantmenu" className="fixed inset-x-0 bottom-0 z-10 flex min-h-17 justify-center gap-4 border-t border-outline bg-white px-4 md:hidden">
      {links.map(link => <NavLink key={link.href} to={link.href} className={({ isActive }) =>
        `grid min-w-20 content-center justify-items-center gap-1 border-t-[3px] text-xs ${isActive ? 'border-accent font-bold' : 'border-transparent'}`}>
        <img src={link.icon} alt="" />
        {link.name}
      </NavLink>)}
    </nav>
  )
}
