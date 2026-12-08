import React from 'react';
import { Globe } from 'lucide-react';
import { useLanguage, Language } from '../../contexts/LanguageContext';

const LanguageSelector: React.FC = () => {
  const { language, setLanguage } = useLanguage();

  const languages = [
    { code: 'tr' as Language, name: 'Türkçe', flag: '🇹🇷' },
    { code: 'en' as Language, name: 'English', flag: '🇺🇸' },
    { code: 'de' as Language, name: 'Deutsch', flag: '🇩🇪' },
  ];

  return (
    <div className="relative group">
      <button className="flex items-center gap-2 px-3 py-2 rounded-lg bg-[#333333] hover:bg-[#444444] transition-colors duration-150">
        <Globe size={16} />
        <span className="text-sm">{languages.find(l => l.code === language)?.flag}</span>
      </button>
      
      <div className="absolute right-0 top-full mt-1 bg-[#222222] rounded-lg shadow-lg border border-[#333333] py-1 z-50 opacity-0 invisible group-hover:opacity-100 group-hover:visible transition-all duration-200">
        {languages.map((lang) => (
          <button
            key={lang.code}
            onClick={() => setLanguage(lang.code)}
            className={`w-full px-4 py-2 text-left hover:bg-[#2A2A2A] flex items-center gap-3 text-sm whitespace-nowrap ${
              language === lang.code ? 'bg-[#2A2A2A] text-[#F8D74B]' : 'text-gray-200'
            }`}
          >
            <span>{lang.flag}</span>
            <span>{lang.name}</span>
          </button>
        ))}
      </div>
    </div>
  );
};

export default LanguageSelector;